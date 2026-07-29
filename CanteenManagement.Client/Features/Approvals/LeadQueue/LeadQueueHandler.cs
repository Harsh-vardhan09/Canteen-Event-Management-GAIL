using CanteenManagement.Client.Features.Realtime;
using CanteenManagement.Shared.Common;
using CanteenManagement.Shared.Data;
using CanteenManagement.Shared.Domain;
using Microsoft.EntityFrameworkCore;

namespace CanteenManagement.Client.Features.Approvals.LeadQueue;

public class LeadQueueHandler(IDbContextFactory<AppDbContext> factory, RequestChangeNotifier notifier)
{
    // PendingLead requests the initiator assigned to this lead (their reporting lead, or an override).
    public async Task<List<EventRequest>> GetQueueAsync(string leadEmpNo)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.EventRequests.AsNoTracking()
            .Where(r => r.Status == RequestStatus.PendingLead && r.AssignedLeadEmpNo == leadEmpNo)
            .Include(r => r.Venue)
            .Include(r => r.Meals).ThenInclude(m => m.Menu)
            .Include(r => r.Caterer)
            .Include(r => r.Initiator)
            .Include(r => r.AssignedLead)
            .Include(r => r.Vips)
            .Include(r => r.Items).ThenInclude(i => i.Item)
            .OrderBy(r => r.CreatedDate)
            .ToListAsync();
    }

    public async Task<int> PendingCountAsync(string leadEmpNo)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.EventRequests.AsNoTracking()
            .CountAsync(r => r.Status == RequestStatus.PendingLead && r.AssignedLeadEmpNo == leadEmpNo);
    }

    public async Task<DecisionOutcome> DecideAsync(string requestId, string leadEmpNo, int actorUserId, bool approve, string? comment)
    {
        if (!approve && string.IsNullOrWhiteSpace(comment))
            return DecisionOutcome.CommentRequired;

        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.LockEventRequestAsync(requestId);

        var req = await db.EventRequests.Include(r => r.Approvals)
            .FirstOrDefaultAsync(r => r.RequestId == requestId);
        if (req is null) return DecisionOutcome.NotFound;
        if (req.Status != RequestStatus.PendingLead) return DecisionOutcome.AlreadyDecided; // stale/double-submit guard

        // Defensive re-check: the actor must be a qualified Lead (grade > 4) AND the lead this
        // request was assigned to (reporting lead or an initiator override). URL tampering is rejected.
        var actor = await db.Employees.FirstOrDefaultAsync(e => e.EmpNo == leadEmpNo);
        if (actor is null || !actor.IsLead || req.AssignedLeadEmpNo != leadEmpNo)
            return DecisionOutcome.Forbidden;

        // Approval moves the request into PendingHR now, so stamp it with the currently designated HR.
        // The snapshot is deliberate: a later change of designated HR leaves in-flight requests put.
        string? designatedHr = null;
        if (approve)
        {
            designatedHr = (await HrRouting.GetSettingAsync(db))?.DesignatedHrEmpNo;
            if (designatedHr is null)
                return DecisionOutcome.HrNotConfigured; // block; request stays PendingLead
        }

        var approval = req.Approvals.First(a => a.Stage == ApprovalStage.Lead);
        approval.ActorUserId = actorUserId;
        approval.Decision = approve ? DecisionType.Approved : DecisionType.Rejected;
        approval.Comment = comment?.Trim();
        approval.DecidedOn = DateTime.Now;

        req.Status = approve ? RequestStatus.PendingHR : RequestStatus.RejectedByLead;
        req.CurrentStage = approve ? ApprovalStage.HR : ApprovalStage.Lead;
        if (approve) req.AssignedHrEmpNo = designatedHr;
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
        notifier.NotifyChanged();
        return DecisionOutcome.Ok;
    }
}
