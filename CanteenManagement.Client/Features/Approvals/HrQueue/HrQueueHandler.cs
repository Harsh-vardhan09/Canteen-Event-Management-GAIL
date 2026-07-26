using CanteenManagement.Shared.Common;
using CanteenManagement.Shared.Data;
using CanteenManagement.Shared.Domain;
using Microsoft.EntityFrameworkCore;

namespace CanteenManagement.Client.Features.Approvals.HrQueue;

public class HrQueueHandler(AppDbContext db)
{
    // All PendingHR requests — any HR user sees the whole queue.
    public Task<List<EventRequest>> GetQueueAsync() =>
        db.EventRequests
            .Where(r => r.Status == RequestStatus.PendingHR)
            .Include(r => r.Venue)
            .Include(r => r.MealTypeMenu)
            .Include(r => r.Caterer)
            .Include(r => r.Initiator)
            .Include(r => r.Vips)
            .Include(r => r.Items).ThenInclude(i => i.Item)
            .OrderBy(r => r.CreatedDate)
            .ToListAsync();

    public async Task<DecisionOutcome> DecideAsync(string requestId, int actorUserId, bool approve, string? comment)
    {
        if (!approve && string.IsNullOrWhiteSpace(comment))
            return DecisionOutcome.CommentRequired;

        await using var tx = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlRawAsync(
            "SELECT request_id FROM event_request WHERE request_id = {0} FOR UPDATE", requestId);

        var req = await db.EventRequests.Include(r => r.Approvals)
            .FirstOrDefaultAsync(r => r.RequestId == requestId);
        if (req is null) return DecisionOutcome.NotFound;
        if (req.Status != RequestStatus.PendingHR) return DecisionOutcome.AlreadyDecided;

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
        return DecisionOutcome.Ok;
    }
}
