using System.Security.Claims;
using CanteenManagement.Shared.Common;
using CanteenManagement.Shared.Data;
using CanteenManagement.Shared.Domain;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;

namespace CanteenManagement.Client.Features.Auth;

public class AuthHandler(AppDbContext db)
{
    // Returns a signed-in principal, or an error code for the login page to render.
    public async Task<(ClaimsPrincipal? principal, string? error)> LoginAsync(string username, string password)
    {
        var user = await db.AppUsers.Include(u => u.Role)
            .FirstOrDefaultAsync(u => u.Username == username);

        // Same generic result whether the user is missing or the password is wrong.
        if (user is null || !BCrypt.Net.BCrypt.Verify(password, user.PasswordHash))
            return (null, "invalid");

        if (user.Status == EntityStatus.Pending)
            return (null, "pending");
        if (user.Status != EntityStatus.Active)
            return (null, "disabled");

        // Employee accounts: role always follows the employee's grade + designation.
        // Re-derive on every login so it self-heals if the master record changed.
        var roleName = user.Role.RoleName;
        int? grade = null;
        if (user.EmpNo is not null)
        {
            var emp = await db.Employees.FirstOrDefaultAsync(e => e.EmpNo == user.EmpNo);
            if (emp is not null)
            {
                grade = emp.Grade;
                roleName = EmployeeRoles.Derive(emp.Designation, emp.Grade);
                if (roleName != user.Role.RoleName)
                {
                    user.RoleId = await db.Roles.Where(r => r.RoleName == roleName).Select(r => r.RoleId).FirstAsync();
                    await db.SaveChangesAsync();
                }
            }
        }

        return (BuildPrincipal(user, roleName, grade), null);
    }

    // Employee accounts activate immediately when emp_no + name match an active employee.
    public async Task<string?> SignupEmployeeAsync(string empNo, string empName, string username, string password)
    {
        empNo = empNo.Trim();
        empName = empName.Trim();
        username = username.Trim();

        var employee = await db.Employees
            .FirstOrDefaultAsync(e => e.EmpNo == empNo && e.EmpName == empName);
        if (employee is null || employee.Status != EntityStatus.Active)
            return "nomatch";

        if (await db.AppUsers.AnyAsync(u => u.Username == username))
            return "userexists";
        if (await db.AppUsers.AnyAsync(u => u.EmpNo == empNo))
            return "empregistered";

        var roleName = EmployeeRoles.Derive(employee.Designation, employee.Grade);
        var role = await db.Roles.FirstAsync(r => r.RoleName == roleName);
        db.AppUsers.Add(new AppUser
        {
            Username = username,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(password),
            RoleId = role.RoleId,
            EmpNo = empNo,
            Status = EntityStatus.Active,
            CreatedDate = DateTime.Now,
        });
        await db.SaveChangesAsync();
        return null;
    }

    // Caterer accounts are created Pending; an admin must approve before login is allowed.
    public async Task<string?> SignupCatererAsync(string catererName, string location, string email,
        string mobile, string username, string password)
    {
        username = username.Trim();
        if (await db.AppUsers.AnyAsync(u => u.Username == username))
            return "userexists";

        var caterer = new CanteenManagement.Shared.Domain.Caterer
        {
            CatererName = catererName.Trim(),
            Location = location.Trim(),
            Email = email.Trim(),
            Mobile = mobile.Trim(),
            Status = EntityStatus.Pending,
            CreatedBy = username,
            CreatedDate = DateTime.Now,
        };
        db.Caterers.Add(caterer);
        await db.SaveChangesAsync();

        var role = await db.Roles.FirstAsync(r => r.RoleName == RoleName.Caterer);
        db.AppUsers.Add(new AppUser
        {
            Username = username,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(password),
            RoleId = role.RoleId,
            CatererId = caterer.CatererId,
            Status = EntityStatus.Pending,
            CreatedDate = DateTime.Now,
        });
        await db.SaveChangesAsync();
        return null;
    }

    private static ClaimsPrincipal BuildPrincipal(AppUser user, RoleName roleName, int? grade)
    {
        var claims = new List<Claim>
        {
            new(AppClaims.UserId, user.UserId.ToString()),
            new(ClaimTypes.Name, user.Username),
            new(ClaimTypes.Role, roleName.ToString()),
        };
        if (user.EmpNo is not null) claims.Add(new(AppClaims.EmpNo, user.EmpNo));
        if (user.CatererId is not null) claims.Add(new(AppClaims.CatererId, user.CatererId.Value.ToString()));
        if (grade is not null) claims.Add(new(AppClaims.Grade, grade.Value.ToString()));

        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        return new ClaimsPrincipal(identity);
    }
}
