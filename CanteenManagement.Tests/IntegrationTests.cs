using System.Net;
using CanteenManagement.Client.Features.Requests.CreateRequest;
using CanteenManagement.Shared.Domain;
using Microsoft.EntityFrameworkCore;
using Xunit;
using static CanteenManagement.Tests.HttpHelpers;

namespace CanteenManagement.Tests;

public class IntegrationTests
{
    [Fact]
    public async Task AuthEndpoints_EmployeeSignupThenLogin_Works()
    {
        using var factory = new TestAppFactory();
        factory.Seed(db => { Seed.Roles(db); Seed.Employee(db, "EMP100", "Test User", grade: 4); });
        var client = factory.NewClient();

        var signup = await PostForm(client, "/signup/employee", "/auth/signup/employee",
            new() { ["empNo"] = "EMP100", ["empName"] = "Test User", ["username"] = "tuser", ["password"] = "Pass@123" });
        Assert.Equal(HttpStatusCode.Redirect, signup.StatusCode);
        Assert.Equal("/login?registered=1", signup.Headers.Location!.ToString());

        var login = await Login(client, "tuser", "Pass@123");
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        Assert.Equal("/", login.Headers.Location!.ToString());
    }

    [Fact]
    public async Task AuthEndpoints_CatererSignup_IsBlockedFromLoginUntilApproved()
    {
        using var factory = new TestAppFactory();
        factory.Seed(Seed.Roles);
        var client = factory.NewClient();

        var signup = await PostForm(client, "/signup/caterer", "/auth/signup/caterer",
            new()
            {
                ["catererName"] = "New Caterer", ["location"] = "Delhi", ["email"] = "n@x.com",
                ["mobile"] = "9", ["username"] = "newcat", ["password"] = "Pass@123",
            });
        Assert.Equal("/login?pending=1", signup.Headers.Location!.ToString());

        var login = await Login(client, "newcat", "Pass@123");
        Assert.Equal("/login?error=pending", login.Headers.Location!.ToString());
    }

    [Fact]
    public async Task FullHappyPath_Lifecycle_ReachesCompletedAndAcceptsReview()
    {
        using var factory = new TestAppFactory();

        // Seed cast + users, then create the request via the handler (creation is interactive-only in the UI).
        Scenario.Ids ids = default!;
        string requestId = "";
        factory.Seed(db =>
        {
            Seed.Roles(db);
            ids = Scenario.Build(db);
            Seed.User(db, "staff", RoleName.Employee, empNo: ids.StaffEmpNo);
            Seed.User(db, "lead", RoleName.Lead, empNo: ids.LeadEmpNo);
            Seed.Employee(db, "EMPHR", "HR Person", grade: 6, designation: "HR Manager"); // "HR" -> HR role
            Seed.User(db, "hr", RoleName.HR, empNo: "EMPHR");
            // caterer user "cata" already seeded by Scenario.Build
        });

        requestId = (await factory.WithScope(db => Scenario.Submit(db, TestDb.Config(7), ids.StaffEmpNo, ids))).RequestId;

        // Lead approves
        var lead = factory.NewClient();
        await Login(lead, "lead", "Pass@123");
        await PostForm(lead, "/approvals/lead", "/approvals/lead/decide",
            new() { ["requestId"] = requestId, ["action"] = "approve" });
        Assert.Equal(RequestStatus.PendingHR, StatusOf(factory, requestId));

        // HR approves
        var hr = factory.NewClient();
        await Login(hr, "hr", "Pass@123");
        await PostForm(hr, "/approvals/hr", "/approvals/hr/decide",
            new() { ["requestId"] = requestId, ["action"] = "approve" });
        Assert.Equal(RequestStatus.PendingCaterer, StatusOf(factory, requestId));

        // Caterer accepts and advances to Completed
        var cat = factory.NewClient();
        await Login(cat, "cata", "Pass@123");
        await PostForm(cat, "/caterer/orders", "/caterer/orders/accept", new() { ["requestId"] = requestId });
        Assert.Equal(RequestStatus.CatererAccepted, StatusOf(factory, requestId));
        for (var i = 0; i < 3; i++)
            await PostForm(cat, "/caterer/orders", "/caterer/orders/advance", new() { ["requestId"] = requestId });
        Assert.Equal(RequestStatus.Completed, StatusOf(factory, requestId));

        // Initiator reviews
        var staff = factory.NewClient();
        await Login(staff, "staff", "Pass@123");
        await PostForm(staff, $"/requests/review/{requestId}", "/requests/review",
            new() { ["requestId"] = requestId, ["rating"] = "5", ["comment"] = "Excellent" });
        Assert.True(factory.WithScope(db => db.RequestReviews.Any(r => r.RequestId == requestId && r.Rating == 5)));
    }

    private static RequestStatus StatusOf(TestAppFactory factory, string id) =>
        factory.WithScope(db => db.EventRequests.AsNoTracking().Single(r => r.RequestId == id).Status);
}
