using CanteenManagement.Client.Features.Approvals;
using CanteenManagement.Shared.Common;
using CanteenManagement.Shared.Data;
using CanteenManagement.Shared.Domain;
using Microsoft.EntityFrameworkCore;

namespace CanteenManagement.Client.Features.Caterer.Orders;

public class CatererOrdersHandler(AppDbContext db)
{
    // List (not array) so EF binds Enumerable.Contains and translates it to SQL IN.
    private static readonly List<RequestStatus> Active =
        [RequestStatus.CatererAccepted, RequestStatus.InPreparation, RequestStatus.Served];

    private IQueryable<EventRequest> WithDetail(IQueryable<EventRequest> q) => q
        .Include(r => r.Venue)
        .Include(r => r.MealTypeMenu)
        .Include(r => r.Caterer)
        .Include(r => r.Initiator)
        .Include(r => r.Vips)
        .Include(r => r.Items).ThenInclude(i => i.Item);

    public Task<List<EventRequest>> GetPendingAsync(int catererId) =>
        WithDetail(db.EventRequests.Where(r => r.CatererId == catererId && r.Status == RequestStatus.PendingCaterer))
            .OrderBy(r => r.CreatedDate).ToListAsync();

    public Task<List<EventRequest>> GetActiveAsync(int catererId) =>
        WithDetail(db.EventRequests.Where(r => r.CatererId == catererId && Active.Contains(r.Status)))
            .OrderBy(r => r.EventDate).ToListAsync();

    public Task<List<EventRequest>> GetCompletedAsync(int catererId) =>
        db.EventRequests.Where(r => r.CatererId == catererId && r.Status == RequestStatus.Completed)
            .OrderByDescending(r => r.UpdatedDate).ToListAsync();

    // The one-way lifecycle after acceptance.
    public static RequestStatus? Next(RequestStatus s) => s switch
    {
        RequestStatus.CatererAccepted => RequestStatus.InPreparation,
        RequestStatus.InPreparation => RequestStatus.Served,
        RequestStatus.Served => RequestStatus.Completed,
        _ => null,
    };

    public Task<DecisionOutcome> AcceptAsync(string requestId, int catererId, int actorUserId) =>
        DecideAsync(requestId, catererId, actorUserId, accept: true, comment: null);

    public Task<DecisionOutcome> DeclineAsync(string requestId, int catererId, int actorUserId, string? comment) =>
        DecideAsync(requestId, catererId, actorUserId, accept: false, comment: comment);

    private async Task<DecisionOutcome> DecideAsync(string requestId, int catererId, int actorUserId, bool accept, string? comment)
    {
        if (!accept && string.IsNullOrWhiteSpace(comment))
            return DecisionOutcome.CommentRequired;

        await using var tx = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlRawAsync(
            "SELECT request_id FROM event_request WHERE request_id = {0} FOR UPDATE", requestId);

        var req = await db.EventRequests.Include(r => r.Approvals).FirstOrDefaultAsync(r => r.RequestId == requestId);
        if (req is null) return DecisionOutcome.NotFound;
        if (req.CatererId != catererId) return DecisionOutcome.Forbidden;   // ownership enforced here, not just UI
        if (req.Status != RequestStatus.PendingCaterer) return DecisionOutcome.AlreadyDecided;

        var approval = req.Approvals.First(a => a.Stage == ApprovalStage.Caterer);
        approval.ActorUserId = actorUserId;
        approval.Decision = accept ? DecisionType.Approved : DecisionType.Rejected;
        approval.Comment = comment?.Trim();
        approval.DecidedOn = DateTime.Now;

        req.Status = accept ? RequestStatus.CatererAccepted : RequestStatus.DeclinedByCaterer;
        req.UpdatedDate = DateTime.Now;

        Notify(req, accept ? $"{requestId} was accepted by the caterer." : $"{requestId} was declined by the caterer.");
        db.AddAudit(actorUserId, accept ? "order.accept" : "order.decline", nameof(EventRequest), requestId, comment);

        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return DecisionOutcome.Ok;
    }

    public async Task<DecisionOutcome> AdvanceAsync(string requestId, int catererId, int actorUserId)
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlRawAsync(
            "SELECT request_id FROM event_request WHERE request_id = {0} FOR UPDATE", requestId);

        var req = await db.EventRequests.FirstOrDefaultAsync(r => r.RequestId == requestId);
        if (req is null) return DecisionOutcome.NotFound;
        if (req.CatererId != catererId) return DecisionOutcome.Forbidden;

        var next = Next(req.Status);
        if (next is null) return DecisionOutcome.AlreadyDecided; // not in an advanceable state

        req.Status = next.Value;
        req.UpdatedDate = DateTime.Now;

        var message = next.Value switch
        {
            RequestStatus.InPreparation => $"{requestId} is now in preparation.",
            RequestStatus.Served => $"{requestId} has been served.",
            RequestStatus.Completed => $"{requestId} is completed.",
            _ => $"{requestId} status updated.",
        };
        Notify(req, message);
        db.AddAudit(actorUserId, $"order.{next.Value}".ToLowerInvariant(), nameof(EventRequest), requestId, null);

        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return DecisionOutcome.Ok;
    }

    private void Notify(EventRequest req, string message) =>
        db.Notifications.Add(new Notification
        {
            EmpNo = req.InitiatorEmpNo,
            RequestId = req.RequestId,
            Message = message,
            CreatedDate = DateTime.Now,
        });
}
