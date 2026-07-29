using CanteenManagement.Shared.Data;
using CanteenManagement.Shared.Domain;
using Microsoft.EntityFrameworkCore;

namespace CanteenManagement.Client.Features.Requests.MyRequests;

public record MyRequestRow(string RequestId, DateOnly EventDate, string MealType, string Caterer, RequestStatus Status,
    ApprovalStage? RejectStage, string? RejectedBy, string? RejectComment, bool HasReview);

public record ItemDetail(string Name, string? Size, int Quantity, decimal UnitPrice);
public record ApprovalRow(ApprovalStage Stage, DecisionType Decision, string? Comment, DateTime? DecidedOn, string? ActorName);
public record RequestDetailVm(EventRequest Request, string VenueName, string MealType, string CatererName,
    List<ItemDetail> Items, List<EventRequestVip> Vips, List<ApprovalRow> Approvals, RequestReview? Review);

public class MyRequestsHandler(IDbContextFactory<AppDbContext> factory)
{
    private static readonly RequestStatus[] RejectedStatuses =
        [RequestStatus.RejectedByLead, RequestStatus.RejectedByHR, RequestStatus.DeclinedByCaterer];

    public async Task<List<MyRequestRow>> GetMineAsync(string empNo)
    {
        await using var db = await factory.CreateDbContextAsync();
        var reqs = await db.EventRequests.AsNoTracking()
            .Where(r => r.InitiatorEmpNo == empNo)
            .OrderByDescending(r => r.CreatedDate)
            .Select(r => new { r.RequestId, r.EventDate, Meals = r.Meals.Select(m => m.Menu.MenuName).ToList(), Caterer = r.Caterer.CatererName, r.Status })
            .ToListAsync();

        // For rejected requests, pull the rejecting approval (stage, actor, comment).
        var rejectedIds = reqs.Where(r => RejectedStatuses.Contains(r.Status)).Select(r => r.RequestId).ToList();
        var rejections = await db.RequestApprovals
            .Where(a => rejectedIds.Contains(a.RequestId) && a.Decision == DecisionType.Rejected)
            .ToListAsync();
        var actorIds = rejections.Where(a => a.ActorUserId != null).Select(a => a.ActorUserId!.Value).Distinct().ToList();
        var actorNames = await (from u in db.AppUsers
                                where actorIds.Contains(u.UserId)
                                join e in db.Employees on u.EmpNo equals e.EmpNo into ej
                                from e in ej.DefaultIfEmpty()
                                select new { u.UserId, Name = e != null ? e.EmpName : u.Username })
                               .ToDictionaryAsync(x => x.UserId, x => x.Name);
        var rejByReq = rejections.ToDictionary(a => a.RequestId);

        // Which of these requests already have a review (to hide the "Leave review" button).
        var reqIds = reqs.Select(r => r.RequestId).ToList();
        var reviewedIds = (await db.RequestReviews.Where(r => reqIds.Contains(r.RequestId))
            .Select(r => r.RequestId).ToListAsync()).ToHashSet();

        return reqs.Select(r =>
        {
            rejByReq.TryGetValue(r.RequestId, out var rej);
            var by = rej?.ActorUserId is int id && actorNames.TryGetValue(id, out var n) ? n : null;
            return new MyRequestRow(r.RequestId, r.EventDate, string.Join(", ", r.Meals), r.Caterer, r.Status,
                rej?.Stage, by, rej?.Comment, reviewedIds.Contains(r.RequestId));
        }).ToList();
    }

    public async Task<List<Notification>> GetUnreadNotificationsAsync(string empNo)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.Notifications.AsNoTracking().Where(n => n.EmpNo == empNo && !n.IsRead)
            .OrderByDescending(n => n.CreatedDate).ToListAsync();
    }

    public async Task DismissNotificationsAsync(string empNo)
    {
        await using var db = await factory.CreateDbContextAsync();
        await db.Notifications.Where(n => n.EmpNo == empNo && !n.IsRead)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.IsRead, true));
    }

    // Returns null if the request doesn't exist or isn't visible to this caller.
    public async Task<RequestDetailVm?> GetDetailAsync(string requestId, string empNo, bool isAdmin)
    {
        await using var db = await factory.CreateDbContextAsync();
        var r = await db.EventRequests.AsNoTracking()
            .Include(x => x.Venue)
            .Include(x => x.Meals).ThenInclude(m => m.Menu)
            .Include(x => x.Caterer)
            .Include(x => x.AssignedLead)
            .Include(x => x.Vips)
            .Include(x => x.Items).ThenInclude(i => i.Item)
            .Include(x => x.Approvals)
            .FirstOrDefaultAsync(x => x.RequestId == requestId);

        if (r is null || (!isAdmin && r.InitiatorEmpNo != empNo))
            return null;

        var actorIds = r.Approvals.Where(a => a.ActorUserId != null).Select(a => a.ActorUserId!.Value).Distinct().ToList();
        var actors = await db.AppUsers.Where(u => actorIds.Contains(u.UserId))
            .ToDictionaryAsync(u => u.UserId, u => u.Username);

        var items = r.Items
            .Select(i => new ItemDetail(i.Item.ItemName, i.Item.Size, i.Quantity, i.UnitPriceSnapshot))
            .ToList();

        var approvals = r.Approvals
            .OrderBy(a => a.Stage)
            .Select(a => new ApprovalRow(a.Stage, a.Decision, a.Comment, a.DecidedOn,
                a.ActorUserId is int id && actors.TryGetValue(id, out var name) ? name : null))
            .ToList();

        var review = await db.RequestReviews.FirstOrDefaultAsync(x => x.RequestId == requestId);

        return new RequestDetailVm(r, r.Venue.VenueName, string.Join(", ", r.Meals.Select(m => m.Menu.MenuName)), r.Caterer.CatererName, items, r.Vips.ToList(), approvals, review);
    }
}
