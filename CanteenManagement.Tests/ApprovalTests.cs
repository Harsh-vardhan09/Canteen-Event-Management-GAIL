using CanteenManagement.Client.Features.Approvals;
using CanteenManagement.Client.Features.Approvals.HrQueue;
using CanteenManagement.Client.Features.Approvals.LeadQueue;
using CanteenManagement.Client.Features.Caterer.Orders;
using CanteenManagement.Shared.Domain;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CanteenManagement.Tests;

public class ApprovalTests
{
    [Fact]
    public async Task LeadQueue_ReturnsOnlyRequestsAssignedToThisLead()
    {
        using var t = new TestDb();
        var ids = Scenario.Build(t.Db);
        // A second lead who another request is assigned to.
        Seed.Employee(t.Db, "EMPLEAD2", "Other Lead", grade: 6);
        Seed.Employee(t.Db, "EMPOTHER", "Other Staff", grade: 4, reportsTo: "EMPLEAD2");

        var (mine, _) = await Scenario.Submit(t, TestDb.Config(7), ids.StaffEmpNo, ids); // -> EMPLEAD
        var (other, _) = await Scenario.Submit(t, TestDb.Config(7), "EMPOTHER", ids, leadEmpNo: "EMPLEAD2");

        var queue = await new LeadQueueHandler(t.Factory, t.Notifier).GetQueueAsync(ids.LeadEmpNo);
        var queueIds = queue.Select(r => r.RequestId).ToList();

        Assert.Contains(mine, queueIds);
        Assert.DoesNotContain(other, queueIds); // assigned to EMPLEAD2
    }

    [Fact]
    public async Task Reject_WithEmptyComment_IsRefused_AtEveryStage()
    {
        using var t = new TestDb();
        var ids = Scenario.Build(t.Db);

        // Lead stage
        var (leadReq, _) = await Scenario.Submit(t, TestDb.Config(7), ids.StaffEmpNo, ids);
        var leadOutcome = await new LeadQueueHandler(t.Factory, t.Notifier).DecideAsync(leadReq, ids.LeadEmpNo, 1, approve: false, comment: "  ");
        Assert.Equal(DecisionOutcome.CommentRequired, leadOutcome);
        Assert.Equal(RequestStatus.PendingLead, (await t.NewContext().EventRequests.FindAsync(leadReq))!.Status);

        // HR stage (senior skips lead -> PendingHR)
        var (hrReq, _) = await Scenario.Submit(t, TestDb.Config(7), ids.SeniorEmpNo, ids);
        var hrOutcome = await new HrQueueHandler(t.Factory, t.Notifier).DecideAsync(hrReq, ids.HrEmpNo, 1, approve: false, comment: "");
        Assert.Equal(DecisionOutcome.CommentRequired, hrOutcome);
        Assert.Equal(RequestStatus.PendingHR, (await t.NewContext().EventRequests.FindAsync(hrReq))!.Status);

        // Caterer stage
        var (catReq, _) = await Scenario.Submit(t, TestDb.Config(7), ids.SeniorEmpNo, ids);
        await Scenario.HrApprove(t, catReq, ids); // -> PendingCaterer
        var catOutcome = await new CatererOrdersHandler(t.Factory, t.Notifier).DeclineAsync(catReq, ids.CatererId, 1, comment: null);
        Assert.Equal(DecisionOutcome.CommentRequired, catOutcome);
        Assert.Equal(RequestStatus.PendingCaterer, (await t.NewContext().EventRequests.FindAsync(catReq))!.Status);
    }

    [Fact]
    public async Task DecidedRequest_CannotBeDecidedAgain()
    {
        using var t = new TestDb();
        var ids = Scenario.Build(t.Db);

        // Lead: approve, then a second lead decision is rejected.
        var (id, _) = await Scenario.Submit(t, TestDb.Config(7), ids.StaffEmpNo, ids);
        Assert.Equal(DecisionOutcome.Ok, await Scenario.LeadApprove(t, id, ids.LeadEmpNo));
        var second = await new LeadQueueHandler(t.Factory, t.Notifier).DecideAsync(id, ids.LeadEmpNo, 1, approve: false, comment: "changed mind");
        Assert.Equal(DecisionOutcome.AlreadyDecided, second);

        // HR: approve, then re-decide rejected.
        Assert.Equal(DecisionOutcome.Ok, await Scenario.HrApprove(t, id, ids));
        var hrAgain = await new HrQueueHandler(t.Factory, t.Notifier).DecideAsync(id, ids.HrEmpNo, 1, approve: true, comment: null);
        Assert.Equal(DecisionOutcome.AlreadyDecided, hrAgain);

        // Caterer: accept, then re-accept rejected.
        Assert.Equal(DecisionOutcome.Ok, await Scenario.CatererAccept(t, id, ids.CatererId));
        var catAgain = await new CatererOrdersHandler(t.Factory, t.Notifier).AcceptAsync(id, ids.CatererId, 1);
        Assert.Equal(DecisionOutcome.AlreadyDecided, catAgain);
    }
}
