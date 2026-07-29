using System.Net;
using CanteenManagement.Client.Features.Approvals;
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
            requestId = (await handler.SubmitAsync(Scenario.BuildInput(ids.StaffEmpNo, ids), null)).RequestId!;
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

            await hrH.DecideAsync(requestId, ids.HrEmpNo, ids.HrUserId, approve: true, comment: null);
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

    [Fact]
    public async Task FullHappyPath_MultiMeal_OverriddenLead_ReachesCompletedAndAcceptsReview()
    {
        using var factory = new TestAppFactory();

        Scenario.Ids ids = default!;
        (int MenuId, int ItemId, decimal Price) second = default;
        string requestId = "";
        factory.Seed(db =>
        {
            Seed.Roles(db);
            ids = Scenario.Build(db, itemPrice: 100m); // EMPSTAFF reports to EMPLEAD; designated HR = EMPHR
            Seed.Employee(db, "EMPLEAD2", "Second Lead", grade: 6, designation: "Manager");
            var (menu, _, item) = Seed.MenuWithItem(db, ids.CatererId, menuName: "Breakfast", price: 50m);
            second = (menu.MenuId, item.ItemId, 50m);
            Seed.User(db, "staff", RoleName.Employee, empNo: ids.StaffEmpNo);
        });

        using (var scope = factory.Services.CreateScope())
        {
            var handler = scope.ServiceProvider.GetRequiredService<CreateRequestHandler>();
            var input = new CreateRequestInput
            {
                Title = "VIP visit",
                EventDate = DateOnly.FromDateTime(DateTime.Today.AddDays(1)),
                VenueId = ids.VenueId,
                CatererId = ids.CatererId,
                InitiatorEmpNo = ids.StaffEmpNo,
                AssignedLeadEmpNo = "EMPLEAD2", // override away from the reporting lead (EMPLEAD)
                LeadOverrideReason = "Reporting lead on leave until 5 Aug",
                Meals =
                [
                    new MealInput { MenuId = second.MenuId, ServingTime = new TimeOnly(8, 0), Headcount = 10, Quantities = new() { [second.ItemId] = 3 } },
                    new MealInput { MenuId = ids.MenuId, ServingTime = new TimeOnly(13, 0), Headcount = 20, Quantities = new() { [ids.ItemId] = 2 } },
                ],
                Vips = [new VipInput { Name = "VIP" }],
            };
            var result = await handler.SubmitAsync(input, null);
            Assert.Equal(SubmitError.None, result.Error);
            requestId = result.RequestId!;
        }

        using (var scope = factory.Services.CreateScope())
        {
            var sp = scope.ServiceProvider;
            var leadH = sp.GetRequiredService<CanteenManagement.Client.Features.Approvals.LeadQueue.LeadQueueHandler>();
            var hrH = sp.GetRequiredService<CanteenManagement.Client.Features.Approvals.HrQueue.HrQueueHandler>();
            var ordersH = sp.GetRequiredService<CanteenManagement.Client.Features.Caterer.Orders.CatererOrdersHandler>();

            // The overridden lead (not the reporting lead) approves.
            Assert.Equal(DecisionOutcome.Ok, await leadH.DecideAsync(requestId, "EMPLEAD2", 1, approve: true, comment: null));
            Assert.Equal(RequestStatus.PendingHR, StatusOf(factory, requestId));

            Assert.Equal(DecisionOutcome.Ok, await hrH.DecideAsync(requestId, ids.HrEmpNo, ids.HrUserId, approve: true, comment: null));
            Assert.Equal(RequestStatus.PendingCaterer, StatusOf(factory, requestId));

            await ordersH.AcceptAsync(requestId, ids.CatererId, 1);
            await ordersH.AdvanceAsync(requestId, ids.CatererId, 1);
            await ordersH.AdvanceAsync(requestId, ids.CatererId, 1);
            await ordersH.AdvanceAsync(requestId, ids.CatererId, 1);
            Assert.Equal(RequestStatus.Completed, StatusOf(factory, requestId));
        }

        Assert.Equal(2, factory.WithScope(db => db.EventRequestMeals.Count(m => m.RequestId == requestId)));

        var staff = factory.NewClient();
        await Login(staff, "staff", "Pass@123");
        await PostForm(staff, $"/requests/review/{requestId}", "/requests/review",
            new() { ["requestId"] = requestId, ["rating"] = "5", ["comment"] = "Excellent" });
        Assert.True(factory.WithScope(db => db.RequestReviews.Any(r => r.RequestId == requestId && r.Rating == 5)));
    }

    [Fact]
    public async Task RejectionAtOverriddenLead_CommentReachesInitiator()
    {
        using var factory = new TestAppFactory();

        Scenario.Ids ids = default!;
        int lead2UserId = 0;
        string requestId = "";
        factory.Seed(db =>
        {
            Seed.Roles(db);
            ids = Scenario.Build(db);
            Seed.Employee(db, "EMPLEAD2", "Second Lead", grade: 6, designation: "Manager");
            lead2UserId = Seed.User(db, "lead2", RoleName.Lead, empNo: "EMPLEAD2").UserId;
            Seed.User(db, "staff", RoleName.Employee, empNo: ids.StaffEmpNo);
        });

        using (var scope = factory.Services.CreateScope())
        {
            var handler = scope.ServiceProvider.GetRequiredService<CreateRequestHandler>();
            var input = Scenario.BuildInput(ids.StaffEmpNo, ids, leadEmpNo: "EMPLEAD2", leadOverrideReason: "Reporting lead on leave");
            requestId = (await handler.SubmitAsync(input, null)).RequestId!;
        }

        using (var scope = factory.Services.CreateScope())
        {
            var leadH = scope.ServiceProvider.GetRequiredService<CanteenManagement.Client.Features.Approvals.LeadQueue.LeadQueueHandler>();
            var outcome = await leadH.DecideAsync(requestId, "EMPLEAD2", lead2UserId, approve: false, comment: "Budget exceeded for this quarter");
            Assert.Equal(DecisionOutcome.Ok, outcome);
        }

        using (var scope = factory.Services.CreateScope())
        {
            var myReqs = scope.ServiceProvider.GetRequiredService<CanteenManagement.Client.Features.Requests.MyRequests.MyRequestsHandler>();
            var row = (await myReqs.GetMineAsync(ids.StaffEmpNo)).Single(r => r.RequestId == requestId);

            Assert.Equal(RequestStatus.RejectedByLead, row.Status);
            Assert.Equal(ApprovalStage.Lead, row.RejectStage);
            Assert.Equal("Budget exceeded for this quarter", row.RejectComment);
            Assert.Equal("Second Lead", row.RejectedBy);
        }
    }

    private static RequestStatus StatusOf(TestAppFactory factory, string id) =>
        factory.WithScope(db => db.EventRequests.AsNoTracking().Single(r => r.RequestId == id).Status);
}
