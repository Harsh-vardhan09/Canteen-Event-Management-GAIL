using CanteenManagement.Shared.Common;
using CanteenManagement.Shared.Data;
using CanteenManagement.Shared.Domain;
using Microsoft.EntityFrameworkCore;

namespace CanteenManagement.Client.Features.Admin;

// Role is derived from designation + grade (read-only); Account/Status describe the login, if any.
public record EmployeeRow(string EmpNo, string EmpName, string Designation, int Grade,
    RoleName DerivedRole, int? UserId, string? Username, EntityStatus? AccountStatus);

public class ManageEmployeesHandler(AppDbContext db)
{
    public async Task<List<EmployeeRow>> GetAllAsync()
    {
        // Left-join employees to their (optional) app_user account. Role is derived for everyone.
        var employees = await db.Employees.OrderBy(e => e.EmpNo).ToListAsync();
        var users = await db.AppUsers.Where(u => u.EmpNo != null).ToListAsync();
        var byEmp = users.ToDictionary(u => u.EmpNo!);

        return employees.Select(e =>
        {
            byEmp.TryGetValue(e.EmpNo, out var u);
            return new EmployeeRow(e.EmpNo, e.EmpName, e.Designation, e.Grade,
                EmployeeRoles.Derive(e.Designation, e.Grade), u?.UserId, u?.Username, u?.Status);
        }).ToList();
    }

    public async Task SetAccountStatusAsync(int userId, bool enable, int? actingUserId)
    {
        var user = await db.AppUsers.FirstOrDefaultAsync(u => u.UserId == userId && u.EmpNo != null);
        if (user is null) return;
        user.Status = enable ? EntityStatus.Active : EntityStatus.Disabled;
        db.AddAudit(actingUserId, enable ? "user.enable" : "user.disable",
            nameof(AppUser), userId.ToString(), null);
        await db.SaveChangesAsync();
    }
}
