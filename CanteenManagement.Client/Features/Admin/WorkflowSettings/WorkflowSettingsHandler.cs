using CanteenManagement.Shared.Common;
using CanteenManagement.Shared.Data;
using CanteenManagement.Shared.Domain;
using Microsoft.EntityFrameworkCore;

namespace CanteenManagement.Client.Features.Admin.WorkflowSettings;

public record WorkflowSettingsVm(
    string? DesignatedEmpNo, string? DesignatedName,
    string? BackupEmpNo, string? BackupName,
    DateTime? UpdatedOn, string? UpdatedByName,
    int InFlightPendingHr,
    List<HrOption> HrUsers);

public enum SaveWorkflowOutcome { Ok, SamePersonForBackup, InvalidHr }

public class WorkflowSettingsHandler(AppDbContext db, CanteenManagement.Client.Features.Realtime.RequestChangeNotifier notifier)
{
    public async Task<WorkflowSettingsVm> GetVmAsync()
    {
        var hrUsers = await HrRouting.ActiveHrUsersAsync(db);
        var setting = await HrRouting.GetSettingAsync(db);
        var names = hrUsers.ToDictionary(h => h.EmpNo, h => h.EmpName);

        string? NameOf(string? emp) =>
            emp is null ? null : names.TryGetValue(emp, out var n) ? n : emp;

        // "By whom" comes from the latest workflow audit row (the admin has no employee record,
        // so WorkflowSetting.updated_by can't hold their identity).
        var lastChange = await db.AuditLogs
            .Where(a => a.EntityName == nameof(WorkflowSetting))
            .OrderByDescending(a => a.CreatedOn)
            .Select(a => new { a.UserId })
            .FirstOrDefaultAsync();
        string? updatedByName = null;
        if (lastChange?.UserId is int uid)
            updatedByName = await (from u in db.AppUsers
                                   where u.UserId == uid
                                   join e in db.Employees on u.EmpNo equals e.EmpNo into ej
                                   from e in ej.DefaultIfEmpty()
                                   select e != null ? e.EmpName : u.Username).FirstOrDefaultAsync();

        var inFlight = await db.EventRequests.CountAsync(r => r.Status == RequestStatus.PendingHR);

        return new WorkflowSettingsVm(
            setting?.DesignatedHrEmpNo, NameOf(setting?.DesignatedHrEmpNo),
            setting?.BackupHrEmpNo, NameOf(setting?.BackupHrEmpNo),
            setting?.UpdatedOn, updatedByName,
            inFlight, hrUsers);
    }

    // Sets the designated (and optional backup) HR. reassignInFlight, when the designated HR
    // actually changes, moves every currently PendingHR request onto the new person.
    public async Task<SaveWorkflowOutcome> SetAsync(string? designatedEmpNo, string? backupEmpNo,
        bool reassignInFlight, int? actorUserId)
    {
        designatedEmpNo = Blank(designatedEmpNo);
        backupEmpNo = Blank(backupEmpNo);

        if (designatedEmpNo is not null && backupEmpNo is not null && designatedEmpNo == backupEmpNo)
            return SaveWorkflowOutcome.SamePersonForBackup;

        var validHr = (await HrRouting.ActiveHrUsersAsync(db)).Select(h => h.EmpNo).ToHashSet();
        if ((designatedEmpNo is not null && !validHr.Contains(designatedEmpNo)) ||
            (backupEmpNo is not null && !validHr.Contains(backupEmpNo)))
            return SaveWorkflowOutcome.InvalidHr;

        await using var tx = await db.Database.BeginTransactionAsync();

        var setting = await db.WorkflowSettings.FirstOrDefaultAsync(w => w.SettingId == HrRouting.SettingId);
        if (setting is null)
        {
            setting = new WorkflowSetting { SettingId = HrRouting.SettingId };
            db.WorkflowSettings.Add(setting);
        }

        var prevDesignated = setting.DesignatedHrEmpNo;
        var prevBackup = setting.BackupHrEmpNo;

        setting.DesignatedHrEmpNo = designatedEmpNo;
        setting.BackupHrEmpNo = backupEmpNo;
        setting.UpdatedOn = DateTime.Now;
        setting.UpdatedBy = null; // admin is not an employee; identity is captured in the audit row

        db.AddAudit(actorUserId, "workflow.hr.designate", nameof(WorkflowSetting), HrRouting.SettingId.ToString(),
            $"designated: {prevDesignated ?? "(none)"} -> {designatedEmpNo ?? "(none)"}; " +
            $"backup: {prevBackup ?? "(none)"} -> {backupEmpNo ?? "(none)"}");

        var designatedChanged = prevDesignated != designatedEmpNo;
        if (reassignInFlight && designatedChanged && designatedEmpNo is not null)
        {
            var moved = await db.EventRequests
                .Where(r => r.Status == RequestStatus.PendingHR && r.AssignedHrEmpNo != designatedEmpNo)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(r => r.AssignedHrEmpNo, designatedEmpNo)
                    .SetProperty(r => r.UpdatedDate, DateTime.Now));
            db.AddAudit(actorUserId, "workflow.hr.reassign.bulk", nameof(WorkflowSetting), HrRouting.SettingId.ToString(),
                $"{moved} in-flight PendingHR request(s) reassigned to {designatedEmpNo}");
        }

        await db.SaveChangesAsync();
        await tx.CommitAsync();
        notifier.NotifyChanged();
        return SaveWorkflowOutcome.Ok;
    }

    private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
