using CanteenManagement.Shared.Domain;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CanteenManagement.Tests;

public class RoutingTests
{
    [Fact]
    public async Task Grade_BelowAutoSkip_WithLead_RoutesToPendingLead()
    {
        using var t = new TestDb();
        var ids = Scenario.Build(t.Db);

        var (id, status) = await Scenario.Submit(t.NewContext(), TestDb.Config(7), ids.StaffEmpNo, ids);

        Assert.Equal(RequestStatus.PendingLead, status);
        // A Lead approval row exists for this request.
        Assert.True(await t.NewContext().RequestApprovals.AnyAsync(a => a.RequestId == id && a.Stage == ApprovalStage.Lead));
    }

    [Fact]
    public async Task Grade_AtOrAboveAutoSkip_RoutesToPendingHR_AndSkipsLead()
    {
        using var t = new TestDb();
        var ids = Scenario.Build(t.Db);

        var (id, status) = await Scenario.Submit(t.NewContext(), TestDb.Config(7), ids.SeniorEmpNo, ids);

        Assert.Equal(RequestStatus.PendingHR, status);
        // No Lead approval row is created when the Lead stage is skipped.
        Assert.False(await t.NewContext().RequestApprovals.AnyAsync(a => a.RequestId == id && a.Stage == ApprovalStage.Lead));
        Assert.True(await t.NewContext().RequestApprovals.AnyAsync(a => a.RequestId == id && a.Stage == ApprovalStage.HR));
    }

    [Fact]
    public async Task NoReportsTo_RoutesToPendingHR_EvenWhenLowGrade()
    {
        using var t = new TestDb();
        var ids = Scenario.Build(t.Db);
        Seed.Employee(t.Db, "EMPORPHAN", "Orphan", grade: 3); // low grade, no reports_to

        var (_, status) = await Scenario.Submit(t.NewContext(), TestDb.Config(7), "EMPORPHAN", ids);

        Assert.Equal(RequestStatus.PendingHR, status);
    }

    [Fact]
    public async Task Submit_SnapshotsUnitPrice_AndSumsEstimatedCost()
    {
        using var t = new TestDb();
        var ids = Scenario.Build(t.Db, itemPrice: 150m);

        var (id, _) = await Scenario.Submit(t.NewContext(), TestDb.Config(7), ids.StaffEmpNo, ids, qty: 3);

        var req = await t.NewContext().EventRequests.Include(r => r.Items).SingleAsync(r => r.RequestId == id);
        Assert.Equal(150m, req.Items.Single().UnitPriceSnapshot);
        Assert.Equal(450m, req.EstimatedCost);
    }
}
