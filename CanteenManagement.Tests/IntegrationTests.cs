using System.Net;
using CanteenManagement.Client.Features.Requests.CreateRequest;
using CanteenManagement.Shared.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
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
            Seed.User(db, "hr", RoleName.HR, empNo: "EMPHR"); // EMPHR + "hruser" already seeded by Scenario.Build
            // caterer user "cata" already seeded by Scenario.Build
        });

        using (var scope = factory.Services.CreateScope())
        {
            var handler = scope.ServiceProvider.GetRequiredService<CreateRequestHandler>();
            requestId = (await handler.SubmitAsync(Scenario.BuildInput(ids.StaffEmpNo, ids), null)).RequestId;
        }

        // The queue pages now act over SignalR (@onclick -> handler), so drive the post-creation
        // lifecycle through the app's DI-resolved handlers rather than the legacy form endpoints.
        using (var scope = factory.Services.CreateScope())
        {
            var sp = scope.ServiceProvider;
            var leadH = sp.GetRequiredService<CanteenManagement.Client.Features.Approvals.LeadQueue.LeadQueueHandler>();
            var hrH = sp.GetRequiredService<CanteenManagement.Client.Features.Approvals.HrQueue.HrQueueHandler>();
            var ordersH = sp.GetRequiredService<CanteenManagement.Client.Features.Caterer.Orders.CatererOrdersHandler>();

            await leadH.DecideAsync(requestId, ids.LeadEmpNo, 1, approve: true, comment: null);
            Assert.Equal(RequestStatus.PendingHR, StatusOf(factory, requestId));

            await hrH.DecideAsync(requestId, ids.HrUserId, approve: true, comment: null);
            Assert.Equal(RequestStatus.PendingCaterer, StatusOf(factory, requestId));

            await ordersH.AcceptAsync(requestId, ids.CatererId, 1);
            Assert.Equal(RequestStatus.CatererAccepted, StatusOf(factory, requestId));
            await ordersH.AdvanceAsync(requestId, ids.CatererId, 1);
            await ordersH.AdvanceAsync(requestId, ids.CatererId, 1);
            await ordersH.AdvanceAsync(requestId, ids.CatererId, 1);
            Assert.Equal(RequestStatus.Completed, StatusOf(factory, requestId));
        }

        // Initiator reviews over HTTP (the review form is still a static-SSR form with an antiforgery token).
        var staff = factory.NewClient();
        await Login(staff, "staff", "Pass@123");
        await PostForm(staff, $"/requests/review/{requestId}", "/requests/review",
            new() { ["requestId"] = requestId, ["rating"] = "5", ["comment"] = "Excellent" });
        Assert.True(factory.WithScope(db => db.RequestReviews.Any(r => r.RequestId == requestId && r.Rating == 5)));
    }

    private static RequestStatus StatusOf(TestAppFactory factory, string id) =>
        factory.WithScope(db => db.EventRequests.AsNoTracking().Single(r => r.RequestId == id).Status);
}
