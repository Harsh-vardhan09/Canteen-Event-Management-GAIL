using CanteenManagement.Client.Features.Approvals;
using CanteenManagement.Client.Features.Approvals.LeadQueue;
using CanteenManagement.Client.Features.Requests.CreateRequest;
using CanteenManagement.Shared.Domain;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CanteenManagement.Tests;

public class SelectableLeadTests
{
    private static void SeedLead2(TestDb t) =>
        Seed.Employee(t.Db, "EMPLEAD2", "Second Lead", grade: 6, designation: "Manager");

    [Fact]
    public async Task Override_RoutesToChosenLead_NotReportingLead_AndSavesReason()
    {
        using var t = new TestDb();
        var ids = Scenario.Build(t.Db);       // staff reports to EMPLEAD
        SeedLead2(t);

        var input = Scenario.BuildInput(ids.StaffEmpNo, ids, leadEmpNo: "EMPLEAD2",
            leadOverrideReason: "Reporting lead on leave until 5 Aug");
        var result = await new CreateRequestHandler(t.Factory, TestDb.Config(7), t.Notifier).SubmitAsync(input, null);

        var req = await t.NewContext().EventRequests.FindAsync(result.RequestId);
        Assert.Equal("EMPLEAD2", req!.AssignedLeadEmpNo);
        Assert.Equal("Reporting lead on leave until 5 Aug", req.LeadOverrideReason);

        var handler = new LeadQueueHandler(t.Factory, t.Notifier);
        Assert.Contains(await handler.GetQueueAsync("EMPLEAD2"), r => r.RequestId == result.RequestId);
        Assert.DoesNotContain(await handler.GetQueueAsync(ids.LeadEmpNo), r => r.RequestId == result.RequestId);
    }

    [Fact]
    public async Task DefaultLead_SavesNoOverrideReason()
    {
        using var t = new TestDb();
        var ids = Scenario.Build(t.Db);

        var input = Scenario.BuildInput(ids.StaffEmpNo, ids, leadOverrideReason: "should be ignored"); // lead == reports_to
        var result = await new CreateRequestHandler(t.Factory, TestDb.Config(7), t.Notifier).SubmitAsync(input, null);

        var req = await t.NewContext().EventRequests.FindAsync(result.RequestId);
        Assert.Equal(ids.LeadEmpNo, req!.AssignedLeadEmpNo);
        Assert.Null(req.LeadOverrideReason); // reason only kept when the lead differs from reports_to
    }

    [Fact]
    public async Task NonAssignedLead_GetsForbidden_EvenThoughQualified()
    {
        using var t = new TestDb();
        var ids = Scenario.Build(t.Db);
        SeedLead2(t);

        // Assigned to EMPLEAD2, but the reporting lead EMPLEAD (also a qualified lead) tries to decide.
        var (id, _) = await Scenario.Submit(t, TestDb.Config(7), ids.StaffEmpNo, ids, leadEmpNo: "EMPLEAD2",
            leadOverrideReason: "Reporting lead on leave");
        var outcome = await new LeadQueueHandler(t.Factory, t.Notifier)
            .DecideAsync(id, ids.LeadEmpNo, 1, approve: true, comment: null);

        Assert.Equal(DecisionOutcome.Forbidden, outcome);
        Assert.Equal(RequestStatus.PendingLead, (await t.NewContext().EventRequests.FindAsync(id))!.Status);
    }

    [Fact]
    public async Task Submit_WithNoLead_WhenNotSkipping_IsRejected()
    {
        using var t = new TestDb();
        var ids = Scenario.Build(t.Db);

        var input = Scenario.BuildInput(ids.StaffEmpNo, ids);
        input.AssignedLeadEmpNo = null;
        var result = await new CreateRequestHandler(t.Factory, TestDb.Config(7), t.Notifier).SubmitAsync(input, null);

        Assert.Equal(SubmitError.LeadRequired, result.Error);
        Assert.False(await t.NewContext().EventRequests.AnyAsync());
    }

    [Fact]
    public async Task Submit_WithNonQualifiedLead_IsRejected()
    {
        using var t = new TestDb();
        var ids = Scenario.Build(t.Db);

        // EMPSTAFF is grade 4 (not > 4) so not an assignable lead.
        var input = Scenario.BuildInput(ids.StaffEmpNo, ids, leadEmpNo: ids.StaffEmpNo);
        var result = await new CreateRequestHandler(t.Factory, TestDb.Config(7), t.Notifier).SubmitAsync(input, null);

        Assert.Equal(SubmitError.LeadInvalid, result.Error);
        Assert.False(await t.NewContext().EventRequests.AnyAsync());
    }

    [Fact]
    public async Task SeniorGrade_SkipsLead_NoLeadAssigned()
    {
        using var t = new TestDb();
        var ids = Scenario.Build(t.Db);

        var (id, status) = await Scenario.Submit(t, TestDb.Config(7), ids.SeniorEmpNo, ids);

        Assert.Equal(RequestStatus.PendingHR, status);
        Assert.Null((await t.NewContext().EventRequests.FindAsync(id))!.AssignedLeadEmpNo);
    }

    [Fact]
    public async Task DefaultLead_EqualsInitiatorReportsTo()
    {
        using var t = new TestDb();
        var ids = Scenario.Build(t.Db); // EMPSTAFF reports to EMPLEAD
        Seed.User(t.Db, "lead", RoleName.Lead, empNo: ids.LeadEmpNo); // the leads dropdown only lists active Lead logins

        var opts = await new CreateRequestHandler(t.Factory, TestDb.Config(7), t.Notifier).GetOptionsAsync(ids.StaffEmpNo);

        Assert.Equal(ids.LeadEmpNo, opts.DefaultLeadEmpNo);
    }

    [Fact]
    public async Task Override_WithoutReason_IsRejected()
    {
        using var t = new TestDb();
        var ids = Scenario.Build(t.Db);
        SeedLead2(t);

        var input = Scenario.BuildInput(ids.StaffEmpNo, ids, leadEmpNo: "EMPLEAD2"); // no reason supplied
        var result = await new CreateRequestHandler(t.Factory, TestDb.Config(7), t.Notifier).SubmitAsync(input, null);

        Assert.Equal(SubmitError.ReasonRequired, result.Error);
        Assert.False(await t.NewContext().EventRequests.AnyAsync());
    }

    [Fact]
    public async Task LowGradeAssignedLead_IsRefusedByApprovalHandler_EvenThoughAssigned()
    {
        using var t = new TestDb();
        var ids = Scenario.Build(t.Db);
        var (id, _) = await Scenario.Submit(t, TestDb.Config(7), ids.StaffEmpNo, ids); // -> EMPLEAD, PendingLead

        // Simulate a stale/tampered assignment to a grade-4 (not > 4) employee; submit-time
        // validation would never allow this, but the approval handler must still refuse it.
        var db = t.NewContext();
        (await db.EventRequests.FindAsync(id))!.AssignedLeadEmpNo = ids.StaffEmpNo;
        await db.SaveChangesAsync();

        var outcome = await new LeadQueueHandler(t.Factory, t.Notifier)
            .DecideAsync(id, ids.StaffEmpNo, 1, approve: true, comment: null);

        Assert.Equal(DecisionOutcome.Forbidden, outcome);
        Assert.Equal(RequestStatus.PendingLead, (await t.NewContext().EventRequests.FindAsync(id))!.Status);
    }
}
