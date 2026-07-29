using CanteenManagement.Client.Features.Realtime;
using CanteenManagement.Shared.Common;
using CanteenManagement.Shared.Data;
using CanteenManagement.Shared.Domain;
using Microsoft.EntityFrameworkCore;

namespace CanteenManagement.Client.Features.Requests.CreateRequest;

public class CreateRequestHandler(IDbContextFactory<AppDbContext> factory, IConfiguration config, RequestChangeNotifier notifier)
{
    public async Task<(List<Venue> venues, List<CanteenManagement.Shared.Domain.Caterer> caterers, List<Menu> mealTypes)> GetOptionsAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        var venues = await db.Venues.AsNoTracking().Where(v => v.Status == EntityStatus.Active).OrderBy(v => v.VenueName).ToListAsync();
        var caterers = await db.Caterers.AsNoTracking().Where(c => c.Status == EntityStatus.Active).OrderBy(c => c.CatererName).ToListAsync();
        var mealTypes = await db.Menus.AsNoTracking().Where(m => m.Status == EntityStatus.Active).OrderBy(m => m.MenuId).ToListAsync();
        return (venues, caterers, mealTypes);
    }

    // Active items for the chosen meal type (Menu) and caterer, grouped by MenuType.
    public async Task<List<MenuGroupVm>> GetMenuItemsAsync(int menuId, int catererId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var items = await db.MenuItems.AsNoTracking()
            .Where(i => i.CatererId == catererId && i.Status == EntityStatus.Active && i.MenuType.MenuId == menuId)
            .Include(i => i.MenuType)
            .OrderBy(i => i.MenuType.MenuTypeName).ThenBy(i => i.ItemName)
            .ToListAsync();

        return items
            .GroupBy(i => i.MenuType.MenuTypeName)
            .Select(g => new MenuGroupVm(g.Key,
                g.Select(i => new ItemLine { ItemId = i.ItemId, Name = i.ItemName, Size = i.Size, Price = i.Price }).ToList()))
            .ToList();
    }

    public async Task<(string RequestId, RequestStatus Status)> SubmitAsync(CreateRequestInput input, int? actingUserId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var emp = await db.Employees.FirstAsync(e => e.EmpNo == input.InitiatorEmpNo);
        var autoSkipMinGrade = config.GetValue<int>("Workflow:AutoSkipLeadMinGrade");
        var skipLead = emp.Grade >= autoSkipMinGrade || emp.ReportsTo is null;

        // Re-read prices from the DB; never trust prices sent by the client.
        var wantedIds = input.Quantities.Where(kv => kv.Value > 0).Select(kv => kv.Key).ToList();
        var items = await db.MenuItems
            .Where(i => wantedIds.Contains(i.ItemId) && i.CatererId == input.CatererId
                        && i.Status == EntityStatus.Active && i.MenuType.MenuId == input.MealMenuId)
            .ToListAsync();

        // ponytail: one row lock per day serializes concurrent submits; fine for internal volume.
        await using var tx = await db.Database.BeginTransactionAsync();

        var dateKey = DateTime.Now.ToString("yyyyMMdd");
        var seq = await db.NextRequestSeqAsync(dateKey);
        var requestId = $"REQ-{dateKey}-{seq:0000}";

        var request = new EventRequest
        {
            RequestId = requestId,
            Title = input.Title.Trim(),
            EventDate = input.EventDate,
            EventTime = input.EventTime,
            VenueId = input.VenueId,
            MealTypeMenuId = input.MealMenuId,
            CatererId = input.CatererId,
            InitiatorEmpNo = input.InitiatorEmpNo,
            Status = skipLead ? RequestStatus.PendingHR : RequestStatus.PendingLead,
            CurrentStage = skipLead ? ApprovalStage.HR : ApprovalStage.Lead,
            CreatedDate = DateTime.Now,
        };

        decimal total = 0;
        foreach (var item in items)
        {
            var qty = input.Quantities[item.ItemId];
            total += qty * item.Price;
            request.Items.Add(new EventRequestItem
            {
                RequestId = requestId,
                ItemId = item.ItemId,
                Quantity = qty,
                UnitPriceSnapshot = item.Price, // frozen at submit time
            });
        }
        request.EstimatedCost = total;

        foreach (var v in input.Vips.Where(v => !string.IsNullOrWhiteSpace(v.Name)))
        {
            request.Vips.Add(new EventRequestVip
            {
                RequestId = requestId,
                VipName = v.Name.Trim(),
                Designation = Blank(v.Designation),
                Organisation = Blank(v.Organisation),
                Remarks = Blank(v.Remarks),
            });
        }

        if (!skipLead)
            request.Approvals.Add(new RequestApproval { RequestId = requestId, Stage = ApprovalStage.Lead, Decision = DecisionType.Pending });
        request.Approvals.Add(new RequestApproval { RequestId = requestId, Stage = ApprovalStage.HR, Decision = DecisionType.Pending });
        request.Approvals.Add(new RequestApproval { RequestId = requestId, Stage = ApprovalStage.Caterer, Decision = DecisionType.Pending });

        db.EventRequests.Add(request);
        db.AddAudit(actingUserId, "request.create", nameof(EventRequest), requestId, $"{request.Status}, est {total:0.00}");
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        notifier.NotifyChanged();
        return (requestId, request.Status);
    }

    private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
