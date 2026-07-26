using CanteenManagement.Shared.Common;
using CanteenManagement.Shared.Data;
using CanteenManagement.Shared.Domain;
using Microsoft.EntityFrameworkCore;

namespace CanteenManagement.Client.Features.Admin;

public record CatererReviewSummary(double Average, int Count);
public record AdminReviewRow(string CatererName, string RequestId, int Rating, string? Comment, DateTime CreatedDate);

public class ManageCaterersHandler(AppDbContext db)
{
    public Task<List<CanteenManagement.Shared.Domain.Caterer>> GetAllAsync() =>
        db.Caterers.OrderBy(c => c.CatererName).ToListAsync();

    public async Task<Dictionary<int, CatererReviewSummary>> GetReviewSummariesAsync()
    {
        var rows = await (from rv in db.RequestReviews
                          join req in db.EventRequests on rv.RequestId equals req.RequestId
                          group rv by req.CatererId into g
                          select new { CatererId = g.Key, Avg = g.Average(x => (double)x.Rating), Count = g.Count() })
                         .ToListAsync();
        return rows.ToDictionary(x => x.CatererId, x => new CatererReviewSummary(x.Avg, x.Count));
    }

    public Task<List<AdminReviewRow>> GetAllReviewsAsync() =>
        (from rv in db.RequestReviews
         join req in db.EventRequests on rv.RequestId equals req.RequestId
         join c in db.Caterers on req.CatererId equals c.CatererId
         orderby rv.CreatedDate descending
         select new AdminReviewRow(c.CatererName, rv.RequestId, rv.Rating, rv.Comment, rv.CreatedDate))
        .ToListAsync();

    // action: approve | suspend | reactivate | remove. Approving also activates the caterer's login.
    public async Task ChangeStatusAsync(int catererId, string action, int? actingUserId)
    {
        var caterer = await db.Caterers.FirstOrDefaultAsync(c => c.CatererId == catererId);
        if (caterer is null) return;

        var linkedUsers = await db.AppUsers.Where(u => u.CatererId == catererId).ToListAsync();

        switch (action)
        {
            case "approve":
                caterer.Status = EntityStatus.Active;
                foreach (var u in linkedUsers) u.Status = EntityStatus.Active;
                break;
            case "suspend":
                caterer.Status = EntityStatus.Suspended;
                foreach (var u in linkedUsers) u.Status = EntityStatus.Disabled;
                break;
            case "reactivate":
                caterer.Status = EntityStatus.Active;
                foreach (var u in linkedUsers) u.Status = EntityStatus.Active;
                break;
            case "remove":
                caterer.Status = EntityStatus.Inactive; // soft delete, never hard delete
                foreach (var u in linkedUsers) u.Status = EntityStatus.Disabled;
                break;
            default:
                return;
        }

        db.AddAudit(actingUserId, $"caterer.{action}", nameof(Caterer), catererId.ToString(),
            $"status -> {caterer.Status}");
        await db.SaveChangesAsync();
    }
}
