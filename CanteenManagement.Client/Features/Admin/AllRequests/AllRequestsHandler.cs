using CanteenManagement.Shared.Common;
using CanteenManagement.Shared.Data;
using CanteenManagement.Shared.Domain;
using Microsoft.EntityFrameworkCore;

namespace CanteenManagement.Client.Features.Admin.AllRequests;

public record AllRequestRow(string RequestId, DateOnly EventDate, RequestStatus Status, string Initiator, string Caterer, decimal EstimatedCost);
public record AuditRow(DateTime When, string? User, string Action, string EntityName, string EntityId, string? Details);
public record ApprovalTrailRow(ApprovalStage Stage, DecisionType Decision, string? Actor, DateTime? DecidedOn, string? Comment);
public record AdminRequestDetailVm(EventRequest Request, string? AssignedHrName, string? AssignedLeadName,
    List<ApprovalTrailRow> Trail, List<AuditRow> Audit, List<HrOption> HrUsers, List<LeadOption> Leads);

public enum CancelOutcome { Ok, NotFound, NotCancellable, ReasonRequired }
public enum ReassignOutcome { Ok, NotFound, NotPending, ReasonRequired, InvalidHr }
public enum ReassignLeadOutcome { Ok, NotFound, NotPending, ReasonRequired, InvalidLead }

public class AllRequestsHandler(AppDbContext db, CanteenManagement.Client.Features.Realtime.RequestChangeNotifier notifier)
{
    private static readonly RequestStatus[] Terminal =
        [RequestStatus.Completed, RequestStatus.CancelledByAdmin,
         RequestStatus.RejectedByLead, RequestStatus.RejectedByHR, RequestStatus.DeclinedByCaterer];

    public async Task<List<AllRequestRow>> SearchAsync(RequestStatus? status, int? catererId,
        string? initiator, string? requestId, DateOnly? from, DateOnly? to)
    {
        var q = db.EventRequests.AsQueryable();
        if (status is not null) q = q.Where(r => r.Status == status);
        if (catererId is not null) q = q.Where(r => r.CatererId == catererId);
        if (!string.IsNullOrWhiteSpace(initiator))
            q = q.Where(r => r.InitiatorEmpNo == initiator || r.Initiator.EmpName.Contains(initiator));
        if (!string.IsNullOrWhiteSpace(requestId)) q = q.Where(r => r.RequestId.Contains(requestId));
        if (from is not null) q = q.Where(r => r.EventDate >= from);
        if (to is not null) q = q.Where(r => r.EventDate <= to);

        return await q.OrderByDescending(r => r.CreatedDate)
            .Select(r => new AllRequestRow(r.RequestId, r.EventDate, r.Status, r.Initiator.EmpName, r.Caterer.CatererName, r.EstimatedCost))
            .ToListAsync();
    }

    public Task<List<CanteenManagement.Shared.Domain.Caterer>> CaterersAsync() =>
        db.Caterers.OrderBy(c => c.CatererName).ToListAsync();

    public async Task<AdminRequestDetailVm?> GetDetailAsync(string requestId)
    {
        var r = await db.EventRequests
            .Include(x => x.Venue).Include(x => x.Meals).ThenInclude(m => m.Menu).Include(x => x.Caterer)
            .Include(x => x.Initiator).Include(x => x.Vips)
            .Include(x => x.Items).ThenInclude(i => i.Item)
            .Include(x => x.Approvals)
            .Include(x => x.AssignedHr)
            .Include(x => x.AssignedLead)
            .FirstOrDefaultAsync(x => x.RequestId == requestId);
        if (r is null) return null;

        var names = await UserNamesAsync();
        var hrUsers = await HrRouting.ActiveHrUsersAsync(db);
        var leads = await LeadRouting.ActiveLeadsAsync(db);

        var trail = r.Approvals.OrderBy(a => a.Stage)
            .Select(a => new ApprovalTrailRow(a.Stage, a.Decision,
                a.ActorUserId is int id && names.TryGetValue(id, out var n) ? n : null, a.DecidedOn, a.Comment))
            .ToList();

        var audit = await db.AuditLogs.Where(a => a.EntityId == requestId)
            .OrderBy(a => a.CreatedOn)
            .Select(a => new AuditRow(a.CreatedOn, a.UserId != null ? names[a.UserId.Value] : null, a.Action, a.EntityName, a.EntityId, a.Details))
            .ToListAsync();

        return new AdminRequestDetailVm(r, r.AssignedHr?.EmpName, r.AssignedLead?.EmpName, trail, audit, hrUsers, leads);
    }

    // Move a single PendingLead request to a different approving lead. Reason mandatory; audited.
    public async Task<ReassignLeadOutcome> ReassignLeadAsync(string requestId, string newLeadEmpNo, string reason, int? actorUserId)
    {
        if (string.IsNullOrWhiteSpace(reason)) return ReassignLeadOutcome.ReasonRequired;

        await using var tx = await db.Database.BeginTransactionAsync();
        await db.LockEventRequestAsync(requestId);

        var req = await db.EventRequests.FirstOrDefaultAsync(r => r.RequestId == requestId);
        if (req is null) return ReassignLeadOutcome.NotFound;
        if (req.Status != RequestStatus.PendingLead) return ReassignLeadOutcome.NotPending;
        if (!await LeadRouting.IsAssignableLeadAsync(db, newLeadEmpNo, req.InitiatorEmpNo))
            return ReassignLeadOutcome.InvalidLead;

        var prev = req.AssignedLeadEmpNo;
        req.AssignedLeadEmpNo = newLeadEmpNo;
        req.LeadOverrideReason = reason.Trim();
        req.UpdatedDate = DateTime.Now;
        db.AddAudit(actorUserId, "request.lead.reassign", nameof(EventRequest), requestId,
            $"{prev ?? "(none)"} -> {newLeadEmpNo}: {reason.Trim()}");

        await db.SaveChangesAsync();
        await tx.CommitAsync();
        notifier.NotifyChanged();
        return ReassignLeadOutcome.Ok;
    }

    // Move a single in-flight (PendingHR) request to a different HR. Reason mandatory; audited.
    public async Task<ReassignOutcome> ReassignHrAsync(string requestId, string newHrEmpNo, string reason, int? actorUserId)
    {
        if (string.IsNullOrWhiteSpace(reason)) return ReassignOutcome.ReasonRequired;
        if (!(await HrRouting.ActiveHrUsersAsync(db)).Any(h => h.EmpNo == newHrEmpNo))
            return ReassignOutcome.InvalidHr;

        await using var tx = await db.Database.BeginTransactionAsync();
        await db.LockEventRequestAsync(requestId);

        var req = await db.EventRequests.FirstOrDefaultAsync(r => r.RequestId == requestId);
        if (req is null) return ReassignOutcome.NotFound;
        if (req.Status != RequestStatus.PendingHR) return ReassignOutcome.NotPending;

        var prev = req.AssignedHrEmpNo;
        req.AssignedHrEmpNo = newHrEmpNo;
        req.UpdatedDate = DateTime.Now;
        db.AddAudit(actorUserId, "request.hr.reassign", nameof(EventRequest), requestId,
            $"{prev ?? "(none)"} -> {newHrEmpNo}: {reason.Trim()}");

        await db.SaveChangesAsync();
        await tx.CommitAsync();
        notifier.NotifyChanged();
        return ReassignOutcome.Ok;
    }

    public async Task<CancelOutcome> CancelAsync(string requestId, string reason, int? actorUserId)
    {
        if (string.IsNullOrWhiteSpace(reason)) return CancelOutcome.ReasonRequired;

        await using var tx = await db.Database.BeginTransactionAsync();
        await db.LockEventRequestAsync(requestId);

        var req = await db.EventRequests.FirstOrDefaultAsync(r => r.RequestId == requestId);
        if (req is null) return CancelOutcome.NotFound;
        if (Terminal.Contains(req.Status)) return CancelOutcome.NotCancellable;

        req.Status = RequestStatus.CancelledByAdmin;
        req.UpdatedDate = DateTime.Now;
        db.Notifications.Add(new Notification
        {
            EmpNo = req.InitiatorEmpNo,
            RequestId = requestId,
            Message = $"{requestId} was cancelled by an administrator: {reason.Trim()}",
            CreatedDate = DateTime.Now,
        });
        db.AddAudit(actorUserId, "request.cancel", nameof(EventRequest), requestId, reason.Trim());

        await db.SaveChangesAsync();
        await tx.CommitAsync();
        notifier.NotifyChanged();
        return CancelOutcome.Ok;
    }

    // Map user_id -> display name (employee name, else username) for actor/audit columns.
    private async Task<Dictionary<int, string>> UserNamesAsync() =>
        await (from u in db.AppUsers
               join e in db.Employees on u.EmpNo equals e.EmpNo into ej
               from e in ej.DefaultIfEmpty()
               select new { u.UserId, Name = e != null ? e.EmpName : u.Username })
              .ToDictionaryAsync(x => x.UserId, x => x.Name);
}
