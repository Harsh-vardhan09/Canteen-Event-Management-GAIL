using CanteenManagement.Shared.Data;
using Microsoft.EntityFrameworkCore;

namespace CanteenManagement.Shared.Common;

// Concurrency primitives that are MySQL-specific in production but must degrade gracefully
// on the SQLite/InMemory providers used by the test suite.
public static class DbConcurrency
{
    public static bool IsMySql(this AppDbContext db) =>
        db.Database.ProviderName?.Contains("MySql", StringComparison.OrdinalIgnoreCase) == true;

    // Row lock held for the current transaction so a concurrent/stale decision can't slip
    // through between status re-check and write. No-op where FOR UPDATE isn't supported.
    public static async Task LockEventRequestAsync(this AppDbContext db, string requestId)
    {
        if (db.IsMySql())
            await db.Database.ExecuteSqlRawAsync(
                "SELECT request_id FROM event_request WHERE request_id = {0} FOR UPDATE", requestId);
    }

    // Atomically bump the per-day counter and return the new value.
    public static async Task<int> NextRequestSeqAsync(this AppDbContext db, string dateKey)
    {
        if (db.IsMySql())
        {
            await db.Database.ExecuteSqlRawAsync(
                "INSERT INTO request_sequence (date_key, last_seq) VALUES ({0}, 1) " +
                "ON DUPLICATE KEY UPDATE last_seq = last_seq + 1", dateKey);
            return await db.RequestSequences.Where(r => r.DateKey == dateKey).Select(r => r.LastSeq).FirstAsync();
        }

        // Portable path (tests): single-connection increment.
        var row = await db.RequestSequences.FirstOrDefaultAsync(r => r.DateKey == dateKey);
        if (row is null)
        {
            row = new Domain.RequestSequence { DateKey = dateKey, LastSeq = 1 };
            db.RequestSequences.Add(row);
        }
        else
        {
            row.LastSeq++;
        }
        await db.SaveChangesAsync();
        return row.LastSeq;
    }
}
