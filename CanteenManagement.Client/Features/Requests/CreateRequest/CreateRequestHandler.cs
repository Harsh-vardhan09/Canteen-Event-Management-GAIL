using CanteenManagement.Client.Features.Realtime;
using CanteenManagement.Shared.Common;
using CanteenManagement.Shared.Data;
using CanteenManagement.Shared.Domain;
using Microsoft.EntityFrameworkCore;

namespace CanteenManagement.Client.Features.Requests.CreateRequest;

public class CreateRequestHandler(IDbContextFactory<AppDbContext> factory, IConfiguration config, RequestChangeNotifier notifier)
{
    public async Task<CreateRequestOptions> GetOptionsAsync(string initiatorEmpNo)
    {
        await using var db = await factory.CreateDbContextAsync();
        var venues = await db.Venues.AsNoTracking().Where(v => v.Status == EntityStatus.Active).OrderBy(v => v.VenueName).ToListAsync();
        var caterers = await db.Caterers.AsNoTracking().Where(c => c.Status == EntityStatus.Active).OrderBy(c => c.CatererName).ToListAsync();
        var mealTypes = await db.Menus.AsNoTracking().Where(m => m.Status == EntityStatus.Active).OrderBy(m => m.MenuId).ToListAsync();

        var emp = await db.Employees.AsNoTracking().FirstAsync(e => e.EmpNo == initiatorEmpNo);
        var skipLead = emp.Grade >= config.GetValue<int>("Workflow:AutoSkipLeadMinGrade");
        var leads = skipLead ? [] : (await LeadRouting.ActiveLeadsAsync(db)).Where(l => l.EmpNo != initiatorEmpNo).ToList();
        // Default only if the reporting lead is itself an assignable lead.
        var defaultLead = leads.Any(l => l.EmpNo == emp.ReportsTo) ? emp.ReportsTo : null;

        return new CreateRequestOptions(venues, caterers, mealTypes, leads, defaultLead, skipLead);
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

    public async Task<SubmitResult> SubmitAsync(CreateRequestInput input, int? actingUserId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var emp = await db.Employees.FirstAsync(e => e.EmpNo == input.InitiatorEmpNo);
        var autoSkipMinGrade = config.GetValue<int>("Workflow:AutoSkipLeadMinGrade");
        // Grade-based skip is the ONLY skip now; a lead is required otherwise (even with no reports_to).
        var skipLead = emp.Grade >= autoSkipMinGrade;

        string? designatedHr = null;
        string? assignedLead = null;
        string? overrideReason = null;
        if (skipLead)
        {
            // Routes straight to HR now, so it must be stamped with the currently designated HR.
            designatedHr = (await HrRouting.GetSettingAsync(db))?.DesignatedHrEmpNo;
            if (designatedHr is null)
                return new SubmitResult(null, default, SubmitError.HrNotConfigured);
        }
        else
        {
            assignedLead = input.AssignedLeadEmpNo?.Trim();
            if (string.IsNullOrEmpty(assignedLead))
                return new SubmitResult(null, default, SubmitError.LeadRequired);
            if (!await LeadRouting.IsAssignableLeadAsync(db, assignedLead, input.InitiatorEmpNo))
                return new SubmitResult(null, default, SubmitError.LeadInvalid);

            // An override only exists relative to a real default: when reports_to isn't itself an
            // assignable lead (e.g. no reports_to at all), any pick is mandatory, not an override.
            var hasAssignableDefault = !string.IsNullOrEmpty(emp.ReportsTo)
                && await LeadRouting.IsAssignableLeadAsync(db, emp.ReportsTo, input.InitiatorEmpNo);
            var isOverride = hasAssignableDefault && assignedLead != emp.ReportsTo;
            if (isOverride && string.IsNullOrWhiteSpace(input.LeadOverrideReason))
                return new SubmitResult(null, default, SubmitError.ReasonRequired);
            overrideReason = isOverride ? Blank(input.LeadOverrideReason) : null;
        }

        var mealInputs = input.Meals.Where(m => m.MenuId > 0).ToList();
        if (mealInputs.Count == 0)
            return new SubmitResult(null, default, SubmitError.NoMeals);
        if (mealInputs.Select(m => m.MenuId).Distinct().Count() != mealInputs.Count)
            return new SubmitResult(null, default, SubmitError.DuplicateMeal);

        // Re-read prices from the DB per meal; never trust prices (or menu membership) sent by the client.
        var allWanted = mealInputs.SelectMany(m => m.Quantities.Where(kv => kv.Value > 0).Select(kv => kv.Key)).Distinct().ToList();
        var priced = await db.MenuItems
            .Where(i => allWanted.Contains(i.ItemId) && i.CatererId == input.CatererId && i.Status == EntityStatus.Active)
            .Include(i => i.MenuType)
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
            VenueId = input.VenueId,
            CatererId = input.CatererId,
            InitiatorEmpNo = input.InitiatorEmpNo,
            AssignedLeadEmpNo = assignedLead,
            LeadOverrideReason = overrideReason,
            AssignedHrEmpNo = designatedHr,
            Status = skipLead ? RequestStatus.PendingHR : RequestStatus.PendingLead,
            CurrentStage = skipLead ? ApprovalStage.HR : ApprovalStage.Lead,
            CreatedDate = DateTime.Now,
        };

        decimal total = 0;
        foreach (var mi in mealInputs)
        {
            var meal = new EventRequestMeal
            {
                RequestId = requestId,
                MenuId = mi.MenuId,
                ServingTime = mi.ServingTime,
                Headcount = mi.Headcount < 1 ? 1 : mi.Headcount,
            };
            // Only items that actually belong to this meal's menu (and this caterer) count.
            foreach (var item in priced.Where(i => i.MenuType.MenuId == mi.MenuId))
            {
                if (!mi.Quantities.TryGetValue(item.ItemId, out var qty) || qty <= 0) continue;
                total += qty * item.Price;
                meal.Items.Add(new EventRequestItem
                {
                    RequestId = requestId,
                    ItemId = item.ItemId,
                    Quantity = qty,
                    UnitPriceSnapshot = item.Price, // frozen at submit time
                });
            }
            if (meal.Items.Count == 0)
                return new SubmitResult(null, default, SubmitError.MealEmpty); // rolls back via tx dispose
            request.Meals.Add(meal);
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
        return new SubmitResult(requestId, request.Status);
    }

    private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
