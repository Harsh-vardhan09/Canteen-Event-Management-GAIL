using CanteenManagement.Client.Features.Approvals.LeadQueue;
using CanteenManagement.Shared.Common;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CanteenManagement.Tests;

public class MigrationSafetyTests
{
    [Fact]
    public async Task SeededWorkflowData_HasNoViolations()
    {
        using var t = new TestDb();
        var ids = Scenario.Build(t.Db);
        await Scenario.ToCompleted(t, TestDb.Config(7), ids);                     // through Lead + HR
        await Scenario.Submit(t, TestDb.Config(7), ids.SeniorEmpNo, ids);         // skip-lead, stops at PendingHR
        var (rejected, _) = await Scenario.Submit(t, TestDb.Config(7), ids.StaffEmpNo, ids);
        await new LeadQueueHandler(t.Factory, t.Notifier)
            .DecideAsync(rejected, ids.LeadEmpNo, 1, approve: false, comment: "no budget");

        var violations = await MigrationSafetyCheck.FindViolationsAsync(t.NewContext());

        Assert.Empty(violations);
    }

    [Fact]
    public async Task Request_MissingAssignedLead_AfterLeadStage_IsFlagged()
    {
        using var t = new TestDb();
        var ids = Scenario.Build(t.Db);
        var (id, _) = await Scenario.Submit(t, TestDb.Config(7), ids.StaffEmpNo, ids); // has a Lead approval row

        var db = t.NewContext();
        (await db.EventRequests.FindAsync(id))!.AssignedLeadEmpNo = null;
        await db.SaveChangesAsync();

        var violations = await MigrationSafetyCheck.FindViolationsAsync(t.NewContext());

        Assert.Contains(violations, v => v.Contains(id) && v.Contains("Lead"));
    }

    [Fact]
    public async Task Request_MissingAssignedHr_AtOrPastPendingHr_IsFlagged()
    {
        using var t = new TestDb();
        var ids = Scenario.Build(t.Db);
        var (id, _) = await Scenario.Submit(t, TestDb.Config(7), ids.SeniorEmpNo, ids); // skip-lead -> PendingHR

        var db = t.NewContext();
        (await db.EventRequests.FindAsync(id))!.AssignedHrEmpNo = null;
        await db.SaveChangesAsync();

        var violations = await MigrationSafetyCheck.FindViolationsAsync(t.NewContext());

        Assert.Contains(violations, v => v.Contains(id) && v.Contains("assigned_hr"));
    }

    [Fact]
    public async Task OrphanedMealsAndItems_FromABotchedDelete_AreFlagged()
    {
        using var t = new TestDb();
        var ids = Scenario.Build(t.Db, itemPrice: 100m);
        var (mealOrphanId, _) = await Scenario.Submit(t, TestDb.Config(7), ids.StaffEmpNo, ids);
        var (itemOrphanId, _) = await Scenario.Submit(t, TestDb.Config(7), ids.StaffEmpNo, ids);

        // Simulate a migration/backfill bug: rows are removed with FK enforcement off, bypassing cascade.
        var conn = t.NewContext().Database.GetDbConnection();
        using (var pragma = conn.CreateCommand()) { pragma.CommandText = "PRAGMA foreign_keys = OFF;"; await pragma.ExecuteNonQueryAsync(); }

        async Task ExecAsync(string sql, string id)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = sql;
            var p = cmd.CreateParameter(); p.ParameterName = "$id"; p.Value = id; cmd.Parameters.Add(p);
            await cmd.ExecuteNonQueryAsync();
        }

        // Only the parent removed: its meal is left pointing at a request that no longer exists.
        await ExecAsync("DELETE FROM event_request WHERE request_id = $id;", mealOrphanId);

        // Parent AND meal removed, but the item survives: it now points at a meal that no longer exists.
        await ExecAsync("DELETE FROM event_request WHERE request_id = $id;", itemOrphanId);
        await ExecAsync("DELETE FROM event_request_meal WHERE request_id = $id;", itemOrphanId);

        var violations = await MigrationSafetyCheck.FindViolationsAsync(t.NewContext());

        Assert.Contains(violations, v => v.Contains("event_request_meal"));
        Assert.Contains(violations, v => v.Contains("event_request_item"));
    }
}
