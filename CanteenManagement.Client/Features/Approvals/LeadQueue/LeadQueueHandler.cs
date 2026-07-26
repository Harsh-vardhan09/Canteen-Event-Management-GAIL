using CanteenManagement.Shared.Common;
using CanteenManagement.Shared.Data;
using CanteenManagement.Shared.Domain;
using Microsoft.EntityFrameworkCore;

namespace CanteenManagement.Client.Features.Approvals.LeadQueue;

public class LeadQueueHandler(AppDbContext db)
{
    // PendingLead requests whose initiator reports to this lead.
    public Task<List<EventRequest>> GetQueueAsync(string leadEmpNo) =>
        db.EventRequests
            .Where(r => r.Status == RequestStatus.PendingLead && r.Initiator.ReportsTo == leadEmpNo)
            .Include(r => r.Venue)
            .Include(r => r.MealTypeMenu)
            .Include(r => r.Caterer)
            .Include(r => r.Initiator)
            .Include(r => r.Vips)
            .Include(r => r.Items).ThenInclude(i => i.Item)
            .OrderBy(r => r.CreatedDate)
            .ToListAsync();

    public async Task<DecisionOutcome> DecideAsync(string requestId, string leadEmpNo, int actorUserId, bool approve, string? comment)
    {
        if (!approve && string.IsNullOrWhiteSpace(comment))
            return DecisionOutcome.CommentRequired;

        await using var tx = await db.Database.BeginTransactionAsync();
        // Lock the row so a concurrent/stale decision can't slip through between check and write.
        await db.Database.ExecuteSqlRawAsync(
            "SELECT request_id FROM event_request WHERE request_id = {0} FOR UPDATE", requestId);

        var req = await db.EventRequests.Include(r => r.Approvals)
            .FirstOrDefaultAsync(r => r.RequestId == requestId);
        if (req is null) return DecisionOutcome.NotFound;
        if (req.Status != RequestStatus.PendingLead) return DecisionOutcome.AlreadyDecided;

        var initiator = await db.Employees.FirstAsync(e => e.EmpNo == req.InitiatorEmpNo);
        if (initiator.ReportsTo != leadEmpNo) return DecisionOutcome.Forbidden;

        var approval = req.Approvals.First(a => a.Stage == ApprovalStage.Lead);
        approval.ActorUserId = actorUserId;
        approval.Decision = approve ? DecisionType.Approved : DecisionType.Rejected;
        approval.Comment = comment?.Trim();
        approval.DecidedOn = DateTime.Now;

        req.Status = approve ? RequestStatus.PendingHR : RequestStatus.RejectedByLead;
        req.CurrentStage = approve ? ApprovalStage.HR : ApprovalStage.Lead;
        req.UpdatedDate = DateTime.Now;

        db.Notifications.Add(new Notification
        {
            EmpNo = req.InitiatorEmpNo,
            RequestId = requestId,
            Message = approve
                ? $"{requestId} was approved by your Lead and is now pending HR."
                : $"{requestId} was rejected by your Lead.",
            CreatedDate = DateTime.Now,
        });
        db.AddAudit(actorUserId, approve ? "request.lead.approve" : "request.lead.reject",
            nameof(EventRequest), requestId, comment);

        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return DecisionOutcome.Ok;
    }
}
