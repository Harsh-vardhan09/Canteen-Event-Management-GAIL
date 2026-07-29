using CanteenManagement.Client.Features.Approvals;
using CanteenManagement.Client.Features.Realtime;
using CanteenManagement.Shared.Common;
using CanteenManagement.Shared.Data;
using CanteenManagement.Shared.Domain;
using Microsoft.EntityFrameworkCore;

namespace CanteenManagement.Client.Features.Caterer.Orders;

public class CatererOrdersHandler(IDbContextFactory<AppDbContext> factory, RequestChangeNotifier notifier)
{
    private static readonly List<RequestStatus> Active =
        [RequestStatus.CatererAccepted, RequestStatus.InPreparation, RequestStatus.Served];

    private static IQueryable<EventRequest> WithDetail(IQueryable<EventRequest> q) => q
        .Include(r => r.Venue)
        .Include(r => r.Meals).ThenInclude(m => m.Menu)
        .Include(r => r.Caterer)
        .Include(r => r.Initiator)
        .Include(r => r.Vips)
        .Include(r => r.Items).ThenInclude(i => i.Item);

    public async Task<List<EventRequest>> GetPendingAsync(int catererId)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await WithDetail(db.EventRequests.AsNoTracking()
            .Where(r => r.CatererId == catererId && r.Status == RequestStatus.PendingCaterer))
            .OrderBy(r => r.CreatedDate).ToListAsync();
    }

    public async Task<List<EventRequest>> GetActiveAsync(int catererId)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await WithDetail(db.EventRequests.AsNoTracking()
            .Where(r => r.CatererId == catererId && Active.Contains(r.Status)))
            .OrderBy(r => r.EventDate).ToListAsync();
    }

    public async Task<List<EventRequest>> GetCompletedAsync(int catererId)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.EventRequests.AsNoTracking()
            .Where(r => r.CatererId == catererId && r.Status == RequestStatus.Completed)
            .OrderByDescending(r => r.UpdatedDate).ToListAsync();
    }

    public async Task<int> PendingCountAsync(int catererId)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.EventRequests.AsNoTracking()
            .CountAsync(r => r.CatererId == catererId && r.Status == RequestStatus.PendingCaterer);
    }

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

        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.LockEventRequestAsync(requestId);

        var req = await db.EventRequests.Include(r => r.Approvals).FirstOrDefaultAsync(r => r.RequestId == requestId);
        if (req is null) return DecisionOutcome.NotFound;
        if (req.CatererId != catererId) return DecisionOutcome.Forbidden;          // ownership enforced here
        if (req.Status != RequestStatus.PendingCaterer) return DecisionOutcome.AlreadyDecided; // stale/double-submit guard

        var approval = req.Approvals.First(a => a.Stage == ApprovalStage.Caterer);
        approval.ActorUserId = actorUserId;
        approval.Decision = accept ? DecisionType.Approved : DecisionType.Rejected;
        approval.Comment = comment?.Trim();
        approval.DecidedOn = DateTime.Now;

        req.Status = accept ? RequestStatus.CatererAccepted : RequestStatus.DeclinedByCaterer;
        req.UpdatedDate = DateTime.Now;

        Notify(db, req, accept ? $"{requestId} was accepted by the caterer." : $"{requestId} was declined by the caterer.");
        db.AddAudit(actorUserId, accept ? "order.accept" : "order.decline", nameof(EventRequest), requestId, comment);

        await db.SaveChangesAsync();
        await tx.CommitAsync();
        notifier.NotifyChanged();
        return DecisionOutcome.Ok;
    }

    public async Task<DecisionOutcome> AdvanceAsync(string requestId, int catererId, int actorUserId)
    {
        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.LockEventRequestAsync(requestId);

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
        Notify(db, req, message);
        db.AddAudit(actorUserId, $"order.{next.Value}".ToLowerInvariant(), nameof(EventRequest), requestId, null);

        await db.SaveChangesAsync();
        await tx.CommitAsync();
        notifier.NotifyChanged();
        return DecisionOutcome.Ok;
    }

    private static void Notify(AppDbContext db, EventRequest req, string message) =>
        db.Notifications.Add(new Notification
        {
            EmpNo = req.InitiatorEmpNo,
            RequestId = req.RequestId,
            Message = message,
            CreatedDate = DateTime.Now,
        });
}
