using CanteenManagement.Client.Features.Realtime;
using CanteenManagement.Shared.Common;
using CanteenManagement.Shared.Data;
using CanteenManagement.Shared.Domain;
using Microsoft.EntityFrameworkCore;

namespace CanteenManagement.Client.Features.Approvals.HrQueue;

public class HrQueueHandler(IDbContextFactory<AppDbContext> factory, RequestChangeNotifier notifier)
{
    public async Task<List<EventRequest>> GetQueueAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.EventRequests.AsNoTracking()
            .Where(r => r.Status == RequestStatus.PendingHR)
            .Include(r => r.Venue)
            .Include(r => r.MealTypeMenu)
            .Include(r => r.Caterer)
            .Include(r => r.Initiator)
            .Include(r => r.Vips)
            .Include(r => r.Items).ThenInclude(i => i.Item)
            .OrderBy(r => r.CreatedDate)
            .ToListAsync();
    }

    public async Task<int> PendingCountAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.EventRequests.AsNoTracking().CountAsync(r => r.Status == RequestStatus.PendingHR);
    }

    public async Task<DecisionOutcome> DecideAsync(string requestId, int actorUserId, bool approve, string? comment)
    {
        if (!approve && string.IsNullOrWhiteSpace(comment))
            return DecisionOutcome.CommentRequired;

        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.LockEventRequestAsync(requestId);

        var req = await db.EventRequests.Include(r => r.Approvals)
            .FirstOrDefaultAsync(r => r.RequestId == requestId);
        if (req is null) return DecisionOutcome.NotFound;
        if (req.Status != RequestStatus.PendingHR) return DecisionOutcome.AlreadyDecided; // stale/double-submit guard

        // Defensive re-check: the actor must actually hold the HR role.
        var actor = await db.AppUsers.Include(u => u.Role).FirstOrDefaultAsync(u => u.UserId == actorUserId);
        if (actor is null || actor.Role.RoleName != RoleName.HR)
            return DecisionOutcome.Forbidden;

        var approval = req.Approvals.First(a => a.Stage == ApprovalStage.HR);
        approval.ActorUserId = actorUserId;
        approval.Decision = approve ? DecisionType.Approved : DecisionType.Rejected;
        approval.Comment = comment?.Trim();
        approval.DecidedOn = DateTime.Now;

        req.Status = approve ? RequestStatus.PendingCaterer : RequestStatus.RejectedByHR;
        req.CurrentStage = approve ? ApprovalStage.Caterer : ApprovalStage.HR;
        req.UpdatedDate = DateTime.Now;

        db.Notifications.Add(new Notification
        {
            EmpNo = req.InitiatorEmpNo,
            RequestId = requestId,
            Message = approve
                ? $"{requestId} was approved by HR and is now with the caterer."
                : $"{requestId} was rejected by HR.",
            CreatedDate = DateTime.Now,
        });
        db.AddAudit(actorUserId, approve ? "request.hr.approve" : "request.hr.reject",
            nameof(EventRequest), requestId, comment);

        await db.SaveChangesAsync();
        await tx.CommitAsync();
        notifier.NotifyChanged();
        return DecisionOutcome.Ok;
    }
}
