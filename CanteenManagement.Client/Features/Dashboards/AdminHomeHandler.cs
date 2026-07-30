using CanteenManagement.Shared.Data;
using CanteenManagement.Shared.Domain;
using Microsoft.EntityFrameworkCore;

namespace CanteenManagement.Client.Features.Dashboards;

public record AdminHomeStats(int PendingMenuApprovals, int PendingCatererApprovals, int OpenRequests, int ActiveEmployees);
public record RecentAuditRow(DateTime When, string? User, string Action, string EntityName);

// Read-only aggregates for the admin dashboard. Reuses the query style already
// used in MisReportsHandler / ManageCaterersHandler — no writes, no new routes.
public class AdminHomeHandler(AppDbContext db)
{
    public async Task<AdminHomeStats> GetStatsAsync()
    {
        var pendingMenuApprovals = await db.MenuItems.CountAsync(i => i.Status == EntityStatus.Pending);
        var pendingCatererApprovals = await db.Caterers.CountAsync(c => c.Status == EntityStatus.Pending);
        // Array.Contains() over an enum array fails EF's SQL translation and falls back to
        // client-side evaluation, which trips a runtime bug in this SDK — explicit != chain
        // translates directly to SQL instead.
        var openRequests = await db.EventRequests.CountAsync(r =>
            r.Status != RequestStatus.Completed &&
            r.Status != RequestStatus.CancelledByAdmin &&
            r.Status != RequestStatus.RejectedByLead &&
            r.Status != RequestStatus.RejectedByHR &&
            r.Status != RequestStatus.DeclinedByCaterer);
        var activeEmployees = await db.Employees.CountAsync(e => e.Status == EntityStatus.Active);

        return new AdminHomeStats(pendingMenuApprovals, pendingCatererApprovals, openRequests, activeEmployees);
    }

    public async Task<List<RecentAuditRow>> GetRecentActivityAsync()
    {
        var logs = await db.AuditLogs.OrderByDescending(a => a.CreatedOn).Take(8).ToListAsync();

        var names = await (from u in db.AppUsers
                           join e in db.Employees on u.EmpNo equals e.EmpNo into ej
                           from e in ej.DefaultIfEmpty()
                           select new { u.UserId, Name = e != null ? e.EmpName : u.Username })
                          .ToDictionaryAsync(x => x.UserId, x => x.Name);

        return logs.Select(a => new RecentAuditRow(a.CreatedOn,
            a.UserId is int id && names.TryGetValue(id, out var n) ? n : (a.UserId?.ToString()),
            a.Action, a.EntityName)).ToList();
    }
}
