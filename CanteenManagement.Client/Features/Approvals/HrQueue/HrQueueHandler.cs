using CanteenManagement.Client.Features.Realtime;
using CanteenManagement.Shared.Common;
using CanteenManagement.Shared.Data;
using CanteenManagement.Shared.Domain;
using Microsoft.EntityFrameworkCore;

namespace CanteenManagement.Client.Features.Approvals.HrQueue;

// A queue row plus, when the viewer is only seeing it as backup, who it's actually assigned to.
public record HrQueueItem(EventRequest Request, string? CoveringForName);

// The HR queue for a specific HR user, with the context needed for the empty state.
public record HrQueueVm(List<HrQueueItem> Items, string? DesignatedHrName, bool Configured);

public class HrQueueHandler(IDbContextFactory<AppDbContext> factory, RequestChangeNotifier notifier)
{
    // Requests at the HR stage that are routed to this HR user (assigned to them, or all of them
    // if this user is the configured backup). Never resolves the designated HR live — it filters
    // on the assigned_hr_emp_no that was stamped when each request entered the HR stage.
    public async Task<HrQueueVm> GetQueueAsync(string hrEmpNo)
    {
        await using var db = await factory.CreateDbContextAsync();
        var setting = await HrRouting.GetSettingAsync(db);
        var amBackup = setting?.BackupHrEmpNo == hrEmpNo;

        string? designatedName = null;
        if (setting?.DesignatedHrEmpNo is string dh)
            designatedName = await db.Employees.Where(e => e.EmpNo == dh).Select(e => e.EmpName).FirstOrDefaultAsync();

        var reqs = await db.EventRequests.AsNoTracking()
            .Where(r => r.Status == RequestStatus.PendingHR && (r.AssignedHrEmpNo == hrEmpNo || amBackup))
            .Include(r => r.Venue)
            .Include(r => r.Meals).ThenInclude(m => m.Menu)
            .Include(r => r.Caterer)
            .Include(r => r.Initiator)
            .Include(r => r.AssignedHr)
            .Include(r => r.AssignedLead)
            .Include(r => r.Vips)
            .Include(r => r.Items).ThenInclude(i => i.Item)
            .OrderBy(r => r.CreatedDate)
            .ToListAsync();

        var items = reqs.Select(r => new HrQueueItem(r,
            r.AssignedHrEmpNo != hrEmpNo ? r.AssignedHr?.EmpName ?? r.AssignedHrEmpNo : null)).ToList();

        return new HrQueueVm(items, designatedName, setting?.DesignatedHrEmpNo is not null);
    }

    public async Task<int> PendingCountAsync(string hrEmpNo)
    {
        await using var db = await factory.CreateDbContextAsync();
        var amBackup = (await HrRouting.GetSettingAsync(db))?.BackupHrEmpNo == hrEmpNo;
        return await db.EventRequests.AsNoTracking()
            .CountAsync(r => r.Status == RequestStatus.PendingHR && (r.AssignedHrEmpNo == hrEmpNo || amBackup));
    }

    public async Task<DecisionOutcome> DecideAsync(string requestId, string hrEmpNo, int actorUserId, bool approve, string? comment)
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

        // Defensive re-check: the actor must hold the HR role AND be the HR this request is routed
        // to (its assigned HR, or the configured backup). A different HR must not decide it by URL.
        var actor = await db.AppUsers.Include(u => u.Role).FirstOrDefaultAsync(u => u.UserId == actorUserId);
        if (actor is null || actor.Role.RoleName != RoleName.HR)
            return DecisionOutcome.Forbidden;
        var backupEmpNo = (await HrRouting.GetSettingAsync(db))?.BackupHrEmpNo;
        if (req.AssignedHrEmpNo != hrEmpNo && hrEmpNo != backupEmpNo)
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
