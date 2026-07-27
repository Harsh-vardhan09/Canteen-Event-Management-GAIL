using CanteenManagement.Shared.Common;
using Xunit;

namespace CanteenManagement.Tests;

public class SequenceTests
{
    [Fact]
    public async Task RequestSequence_ProducesUniqueIncrementingValues()
    {
        using var t = new TestDb();
        const string dateKey = "20260101";

        var seqs = new List<int>();
        for (var i = 0; i < 50; i++)
            seqs.Add(await t.NewContext().NextRequestSeqAsync(dateKey));

        // All unique and 1..50 in order.
        Assert.Equal(50, seqs.Distinct().Count());
        Assert.Equal(Enumerable.Range(1, 50), seqs);
    }

    [Fact]
    public async Task SubmittingMultipleRequests_YieldsDistinctRequestIds()
    {
        using var t = new TestDb();
        var ids = Scenario.Build(t.Db);

        var r1 = await Scenario.Submit(t.NewContext(), TestDb.Config(7), ids.StaffEmpNo, ids);
        var r2 = await Scenario.Submit(t.NewContext(), TestDb.Config(7), ids.StaffEmpNo, ids);
        var r3 = await Scenario.Submit(t.NewContext(), TestDb.Config(7), ids.StaffEmpNo, ids);

        var set = new HashSet<string> { r1.RequestId, r2.RequestId, r3.RequestId };
        Assert.Equal(3, set.Count);
        Assert.All(set, id => Assert.StartsWith("REQ-", id));
    }
}
