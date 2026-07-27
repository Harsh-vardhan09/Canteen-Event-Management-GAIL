using CanteenManagement.Shared.Data;
using Microsoft.EntityFrameworkCore;

namespace CanteenManagement.Client.Features.Admin.AuditTrail;

public record AuditEntry(DateTime When, string? User, string Action, string EntityName, string EntityId, string? Details);

public class AuditTrailHandler(AppDbContext db)
{
    public async Task<List<AuditEntry>> SearchAsync(string? search, DateOnly? from, DateOnly? to)
    {
        var q = db.AuditLogs.AsQueryable();
        if (!string.IsNullOrWhiteSpace(search))
            q = q.Where(a => a.Action.Contains(search) || a.EntityName.Contains(search)
                             || a.EntityId.Contains(search) || (a.Details != null && a.Details.Contains(search)));
        if (from is not null) q = q.Where(a => a.CreatedOn >= from.Value.ToDateTime(TimeOnly.MinValue));
        if (to is not null) q = q.Where(a => a.CreatedOn < to.Value.AddDays(1).ToDateTime(TimeOnly.MinValue));

        var logs = await q.OrderByDescending(a => a.CreatedOn).Take(500).ToListAsync();

        var names = await (from u in db.AppUsers
                           join e in db.Employees on u.EmpNo equals e.EmpNo into ej
                           from e in ej.DefaultIfEmpty()
                           select new { u.UserId, Name = e != null ? e.EmpName : u.Username })
                          .ToDictionaryAsync(x => x.UserId, x => x.Name);

        return logs.Select(a => new AuditEntry(a.CreatedOn,
            a.UserId is int id && names.TryGetValue(id, out var n) ? n : (a.UserId?.ToString()),
            a.Action, a.EntityName, a.EntityId, a.Details)).ToList();
    }
}
