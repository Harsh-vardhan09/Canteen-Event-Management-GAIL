using CanteenManagement.Shared.Data;
using CanteenManagement.Shared.Domain;
using Microsoft.EntityFrameworkCore;

namespace CanteenManagement.Shared.Common;

// One HR employee the admin can route requests to (with enough detail to tell people apart).
public record HrOption(string EmpNo, string EmpName, string Designation, string Location);

// Admin-designated HR routing. Reads the single WorkflowSetting row (id = 1).
// Shared so CreateRequest, LeadQueue, HrQueue and the admin slices don't reach into each other.
public static class HrRouting
{
    public const int SettingId = 1;

    public static Task<WorkflowSetting?> GetSettingAsync(AppDbContext db) =>
        db.WorkflowSettings.AsNoTracking().FirstOrDefaultAsync(w => w.SettingId == SettingId);

    // Employees with an Active HR login — the pool the admin picks the designated/backup HR from.
    public static Task<List<HrOption>> ActiveHrUsersAsync(AppDbContext db) =>
        (from u in db.AppUsers
         join e in db.Employees on u.EmpNo equals e.EmpNo
         where u.Role.RoleName == RoleName.HR && u.Status == EntityStatus.Active
         orderby e.EmpName
         select new HrOption(e.EmpNo, e.EmpName, e.Designation, e.Location)).ToListAsync();
}
