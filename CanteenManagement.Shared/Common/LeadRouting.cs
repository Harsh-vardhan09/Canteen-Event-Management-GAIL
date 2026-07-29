using CanteenManagement.Shared.Data;
using CanteenManagement.Shared.Domain;
using Microsoft.EntityFrameworkCore;

namespace CanteenManagement.Shared.Common;

// A lead an initiator (or admin) can pick to approve a request.
public record LeadOption(string EmpNo, string EmpName, string Designation, int Grade);

// Who is allowed to approve as a Lead: an Active AppUser with the Lead role and grade above the
// lead threshold. Shared by CreateRequest (dropdown) and AllRequests (admin reassign).
public static class LeadRouting
{
    public static Task<List<LeadOption>> ActiveLeadsAsync(AppDbContext db) =>
        (from u in db.AppUsers
         join e in db.Employees on u.EmpNo equals e.EmpNo
         where u.Role.RoleName == RoleName.Lead && u.Status == EntityStatus.Active && e.Grade > EmployeeRoles.LeadMinGrade
         orderby e.EmpName
         select new LeadOption(e.EmpNo, e.EmpName, e.Designation, e.Grade)).ToListAsync();

    // Trust-boundary check: the chosen lead must be a qualified, active lead and not the initiator.
    // Validated against the employee record (grade + status) since that's what decision-time enforces.
    public static async Task<bool> IsAssignableLeadAsync(AppDbContext db, string leadEmpNo, string initiatorEmpNo)
    {
        if (string.IsNullOrWhiteSpace(leadEmpNo) || leadEmpNo == initiatorEmpNo) return false;
        var lead = await db.Employees.FirstOrDefaultAsync(e => e.EmpNo == leadEmpNo);
        return lead is { Status: EntityStatus.Active } && lead.Grade > EmployeeRoles.LeadMinGrade;
    }
}
