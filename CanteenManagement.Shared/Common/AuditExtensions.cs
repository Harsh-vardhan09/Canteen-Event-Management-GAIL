using CanteenManagement.Shared.Data;
using CanteenManagement.Shared.Domain;

namespace CanteenManagement.Shared.Common;

// Shared by every slice that mutates data — CLAUDE.md: "Every status/decision change writes a row to audit_log."
// Adds the row to the change tracker; the caller's SaveChanges persists it in the same transaction.
public static class AuditExtensions
{
    public static void AddAudit(this AppDbContext db, int? userId, string action,
        string entityName, string entityId, string? details = null)
    {
        db.AuditLogs.Add(new AuditLog
        {
            UserId = userId,
            Action = action,
            EntityName = entityName,
            EntityId = entityId,
            Details = details,
            CreatedOn = DateTime.Now,
        });
    }
}
