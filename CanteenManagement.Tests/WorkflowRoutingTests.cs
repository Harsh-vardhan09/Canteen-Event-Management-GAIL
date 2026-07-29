using CanteenManagement.Client.Features.Admin.WorkflowSettings;
using CanteenManagement.Client.Features.Approvals;
using CanteenManagement.Client.Features.Approvals.HrQueue;
using CanteenManagement.Client.Features.Requests.CreateRequest;
using CanteenManagement.Shared.Domain;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CanteenManagement.Tests;

public class WorkflowRoutingTests
{
    // A second HR user, to prove requests route only to the designated one.
    private static string SeedHrB(TestDb t)
    {
        Seed.Employee(t.Db, "EMPHRB", "HR Backup Person", grade: 6, designation: "HR Officer");
        Seed.User(t.Db, "hrb", RoleName.HR, empNo: "EMPHRB");
        return "EMPHRB";
    }

    [Fact]
    public async Task Request_RoutesOnlyToDesignatedHr_NotOtherHr()
    {
        using var t = new TestDb();
        var ids = Scenario.Build(t.Db);       // designated HR = EMPHR
        SeedHrB(t);

        var (id, _) = await Scenario.Submit(t, TestDb.Config(7), ids.SeniorEmpNo, ids); // skips lead -> PendingHR

        var handler = new HrQueueHandler(t.Factory, t.Notifier);
        var mine = await handler.GetQueueAsync("EMPHR");
        var theirs = await handler.GetQueueAsync("EMPHRB");

        Assert.Contains(mine.Items, i => i.Request.RequestId == id);
        Assert.DoesNotContain(theirs.Items, i => i.Request.RequestId == id);
        Assert.Empty(theirs.Items);
    }

    [Fact]
    public async Task NonAssignedHr_GetsForbidden_WhenDecidingDirectly()
    {
        using var t = new TestDb();
        var ids = Scenario.Build(t.Db);
        SeedHrB(t);
        var hrbUserId = t.Db.AppUsers.Single(u => u.Username == "hrb").UserId;

        var (id, _) = await Scenario.Submit(t, TestDb.Config(7), ids.SeniorEmpNo, ids);

        // HR-B (not the assigned HR, not a backup) tries to approve by hitting the handler directly.
        var outcome = await new HrQueueHandler(t.Factory, t.Notifier)
            .DecideAsync(id, "EMPHRB", hrbUserId, approve: true, comment: null);

        Assert.Equal(DecisionOutcome.Forbidden, outcome);
        Assert.Equal(RequestStatus.PendingHR, (await t.NewContext().EventRequests.FindAsync(id))!.Status);
    }

    [Fact]
    public async Task BackupHr_CanSeeAndDecide()
    {
        using var t = new TestDb();
        var ids = Scenario.Build(t.Db);
        SeedHrB(t);
        Seed.DesignatedHr(t.Db, "EMPHR", backupEmpNo: "EMPHRB"); // EMPHRB is now backup
        var hrbUserId = t.Db.AppUsers.Single(u => u.Username == "hrb").UserId;

        var (id, _) = await Scenario.Submit(t, TestDb.Config(7), ids.SeniorEmpNo, ids);

        var handler = new HrQueueHandler(t.Factory, t.Notifier);
        var backupQueue = await handler.GetQueueAsync("EMPHRB");
        Assert.Contains(backupQueue.Items, i => i.Request.RequestId == id && i.CoveringForName == "HR Person");

        var outcome = await handler.DecideAsync(id, "EMPHRB", hrbUserId, approve: true, comment: null);
        Assert.Equal(DecisionOutcome.Ok, outcome);
        Assert.Equal(RequestStatus.PendingCaterer, (await t.NewContext().EventRequests.FindAsync(id))!.Status);
    }

    [Fact]
    public async Task NoDesignatedHr_BlocksSkipSubmit()
    {
        using var t = new TestDb();
        var ids = Scenario.Build(t.Db);
        Seed.DesignatedHr(t.Db, null); // clear the designated HR

        var result = await new CreateRequestHandler(t.Factory, TestDb.Config(7), t.Notifier)
            .SubmitAsync(Scenario.BuildInput(ids.SeniorEmpNo, ids), null);

        Assert.Equal(SubmitError.HrNotConfigured, result.Error);
        Assert.Null(result.RequestId);
        Assert.False(await t.NewContext().EventRequests.AnyAsync()); // nothing left in limbo
    }

    [Fact]
    public async Task NoDesignatedHr_BlocksLeadApproval_RequestStaysPendingLead()
    {
        using var t = new TestDb();
        var ids = Scenario.Build(t.Db);
        var (id, _) = await Scenario.Submit(t, TestDb.Config(7), ids.StaffEmpNo, ids); // -> PendingLead
        Seed.DesignatedHr(t.Db, null); // admin clears designated HR before the lead acts

        var outcome = await Scenario.LeadApprove(t, id, ids.LeadEmpNo);

        Assert.Equal(DecisionOutcome.HrNotConfigured, outcome);
        Assert.Equal(RequestStatus.PendingLead, (await t.NewContext().EventRequests.FindAsync(id))!.Status);
    }

    [Fact]
    public async Task LeadApproval_SnapshotsDesignatedHr_AtApprovalTime()
    {
        using var t = new TestDb();
        var ids = Scenario.Build(t.Db);
        SeedHrB(t);
        var (id, _) = await Scenario.Submit(t, TestDb.Config(7), ids.StaffEmpNo, ids); // PendingLead, HR not yet stamped
        Assert.Null((await t.NewContext().EventRequests.FindAsync(id))!.AssignedHrEmpNo);

        Seed.DesignatedHr(t.Db, "EMPHRB");                 // designated HR changes before the lead acts
        await Scenario.LeadApprove(t, id, ids.LeadEmpNo);  // stamps the *current* designated HR

        Assert.Equal("EMPHRB", (await t.NewContext().EventRequests.FindAsync(id))!.AssignedHrEmpNo);
    }

    [Fact]
    public async Task SetBackupSameAsDesignated_IsRejected()
    {
        using var t = new TestDb();
        Scenario.Build(t.Db);
        var handler = new WorkflowSettingsHandler(t.Db, t.Notifier);

        var outcome = await handler.SetAsync("EMPHR", "EMPHR", reassignInFlight: false, actorUserId: null);

        Assert.Equal(SaveWorkflowOutcome.SamePersonForBackup, outcome);
    }

    [Fact]
    public async Task ChangeDesignatedHr_WithReassign_MovesInFlightRequests()
    {
        using var t = new TestDb();
        var ids = Scenario.Build(t.Db);
        SeedHrB(t);
        var (id, _) = await Scenario.Submit(t, TestDb.Config(7), ids.SeniorEmpNo, ids); // assigned EMPHR
        Assert.Equal("EMPHR", (await t.NewContext().EventRequests.FindAsync(id))!.AssignedHrEmpNo);

        await new WorkflowSettingsHandler(t.Db, t.Notifier)
            .SetAsync("EMPHRB", null, reassignInFlight: true, actorUserId: null);

        Assert.Equal("EMPHRB", (await t.NewContext().EventRequests.FindAsync(id))!.AssignedHrEmpNo);
    }

    [Fact]
    public async Task ChangeDesignatedHr_WithoutReassign_LeavesInFlightRequestsUntouched()
    {
        using var t = new TestDb();
        var ids = Scenario.Build(t.Db);
        SeedHrB(t);
        var (id, _) = await Scenario.Submit(t, TestDb.Config(7), ids.SeniorEmpNo, ids); // assigned EMPHR
        Assert.Equal("EMPHR", (await t.NewContext().EventRequests.FindAsync(id))!.AssignedHrEmpNo);

        await new WorkflowSettingsHandler(t.Db, t.Notifier)
            .SetAsync("EMPHRB", null, reassignInFlight: false, actorUserId: null);

        Assert.Equal("EMPHR", (await t.NewContext().EventRequests.FindAsync(id))!.AssignedHrEmpNo);
    }
}
