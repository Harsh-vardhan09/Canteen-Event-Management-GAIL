using CanteenManagement.Shared.Common;
using CanteenManagement.Shared.Data;
using CanteenManagement.Shared.Domain;
using Microsoft.EntityFrameworkCore;

namespace CanteenManagement.Client.Features.Admin;

public record EmployeeRow(string EmpNo, string EmpName, string Designation, int Grade,
    int? UserId, string? Username, RoleName? Role, EntityStatus? AccountStatus);

public class ManageEmployeesHandler(AppDbContext db)
{
    public async Task<List<EmployeeRow>> GetAllAsync()
    {
        // Left-join employees to their (optional) app_user account.
        var employees = await db.Employees.OrderBy(e => e.EmpNo).ToListAsync();
        var users = await db.AppUsers.Include(u => u.Role)
            .Where(u => u.EmpNo != null).ToListAsync();
        var byEmp = users.ToDictionary(u => u.EmpNo!);

        return employees.Select(e =>
        {
            byEmp.TryGetValue(e.EmpNo, out var u);
            return new EmployeeRow(e.EmpNo, e.EmpName, e.Designation, e.Grade,
                u?.UserId, u?.Username, u?.Role.RoleName, u?.Status);
        }).ToList();
    }

    // Only Employee/Lead/HR/Admin are assignable here; Caterer role is not an employee role.
    public async Task SetRoleAsync(int userId, RoleName roleName, int? actingUserId)
    {
        if (roleName == RoleName.Caterer) return;
        var user = await db.AppUsers.FirstOrDefaultAsync(u => u.UserId == userId && u.EmpNo != null);
        if (user is null) return;
        var role = await db.Roles.FirstAsync(r => r.RoleName == roleName);
        user.RoleId = role.RoleId;
        db.AddAudit(actingUserId, "user.setrole", nameof(AppUser), userId.ToString(), roleName.ToString());
        await db.SaveChangesAsync();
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
