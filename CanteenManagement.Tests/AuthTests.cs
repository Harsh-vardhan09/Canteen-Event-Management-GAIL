using CanteenManagement.Client.Features.Auth;
using CanteenManagement.Shared.Domain;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CanteenManagement.Tests;

public class AuthTests
{
    [Fact]
    public async Task EmployeeSignup_ValidEmpNoAndName_CreatesActiveAccount()
    {
        using var t = new TestDb();
        Seed.Employee(t.Db, "EMP100", "Test User", grade: 3); // grade < 4 -> Employee

        var error = await new AuthHandler(t.NewContext()).SignupEmployeeAsync("EMP100", "Test User", "tuser", "Pass@123");

        Assert.Null(error);
        var user = await t.NewContext().AppUsers.Include(u => u.Role).SingleAsync(u => u.Username == "tuser");
        Assert.Equal(EntityStatus.Active, user.Status);
        Assert.Equal(RoleName.Employee, user.Role.RoleName);
        Assert.Equal("EMP100", user.EmpNo);
    }

    [Theory]
    [InlineData(3, "Officer", RoleName.Employee)]   // grade < 4 -> Employee
    [InlineData(4, "Engineer", RoleName.Lead)]      // grade >= 4 -> Lead
    [InlineData(6, "Manager", RoleName.Lead)]
    [InlineData(7, "DGM (HR)", RoleName.HR)]        // "HR" in designation wins over grade
    [InlineData(3, "HR Officer", RoleName.HR)]      // HR by designation even at low grade
    public async Task EmployeeSignup_DerivesRole_FromDesignationThenGrade(int grade, string designation, RoleName expected)
    {
        using var t = new TestDb();
        Seed.Employee(t.Db, "EMP200", "Role Person", grade: grade, designation: designation);

        var error = await new AuthHandler(t.NewContext()).SignupEmployeeAsync("EMP200", "Role Person", "rp", "Pass@123");

        Assert.Null(error);
        var user = await t.NewContext().AppUsers.Include(u => u.Role).SingleAsync(u => u.Username == "rp");
        Assert.Equal(expected, user.Role.RoleName);
    }

    [Fact]
    public async Task EmployeeSignup_InvalidEmpNo_Fails()
    {
        using var t = new TestDb();
        Seed.Employee(t.Db, "EMP100", "Test User", grade: 4);

        var error = await new AuthHandler(t.NewContext()).SignupEmployeeAsync("EMP999", "Ghost", "ghost", "Pass@123");

        Assert.Equal("nomatch", error);
        Assert.False(await t.NewContext().AppUsers.AnyAsync(u => u.Username == "ghost"));
    }

    [Fact]
    public async Task EmployeeSignup_NameMismatch_Fails()
    {
        using var t = new TestDb();
        Seed.Employee(t.Db, "EMP100", "Test User", grade: 4);

        var error = await new AuthHandler(t.NewContext()).SignupEmployeeAsync("EMP100", "Wrong Name", "tuser", "Pass@123");

        Assert.Equal("nomatch", error);
        Assert.False(await t.NewContext().AppUsers.AnyAsync(u => u.Username == "tuser"));
    }

    [Fact]
    public async Task CatererSignup_CreatesPendingRecords_AndLoginBlockedUntilApproved()
    {
        using var t = new TestDb();

        var error = await new AuthHandler(t.NewContext())
            .SignupCatererAsync("New Caterer", "Delhi", "n@x.com", "9", "newcat", "Pass@123");
        Assert.Null(error);

        var caterer = await t.NewContext().Caterers.SingleAsync(c => c.CatererName == "New Caterer");
        var user = await t.NewContext().AppUsers.SingleAsync(u => u.Username == "newcat");
        Assert.Equal(EntityStatus.Pending, caterer.Status);
        Assert.Equal(EntityStatus.Pending, user.Status);

        // Login is blocked while pending.
        var (principal, loginError) = await new AuthHandler(t.NewContext()).LoginAsync("newcat", "Pass@123");
        Assert.Null(principal);
        Assert.Equal("pending", loginError);

        // Admin approves -> login now succeeds.
        await using (var db = t.NewContext())
        {
            var u = await db.AppUsers.SingleAsync(x => x.Username == "newcat");
            var c = await db.Caterers.SingleAsync(x => x.CatererName == "New Caterer");
            u.Status = EntityStatus.Active;
            c.Status = EntityStatus.Active;
            await db.SaveChangesAsync();
        }

        var (principal2, loginError2) = await new AuthHandler(t.NewContext()).LoginAsync("newcat", "Pass@123");
        Assert.NotNull(principal2);
        Assert.Null(loginError2);
        Assert.True(principal2!.IsInRole("Caterer"));
    }

    [Fact]
    public async Task Login_WrongPassword_ReturnsGenericInvalid()
    {
        using var t = new TestDb();
        Seed.Employee(t.Db, "EMP100", "Test User", grade: 4);
        Seed.User(t.Db, "tuser", RoleName.Employee, empNo: "EMP100");

        var (principal, error) = await new AuthHandler(t.NewContext()).LoginAsync("tuser", "wrong");

        Assert.Null(principal);
        Assert.Equal("invalid", error);
    }
}
