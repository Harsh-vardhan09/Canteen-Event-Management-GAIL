using CanteenManagement.Shared.Data;
using Microsoft.EntityFrameworkCore;

namespace CanteenManagement.Client.Features.Dashboards;

public record CatererReviewRow(string RequestId, int Rating, string? Comment, DateTime CreatedDate);

public class CatererHomeHandler(AppDbContext db)
{
    public async Task<(List<CatererReviewRow> reviews, double? average)> GetReviewsAsync(int catererId)
    {
        var reviews = await (from rv in db.RequestReviews
                             join req in db.EventRequests on rv.RequestId equals req.RequestId
                             where req.CatererId == catererId
                             orderby rv.CreatedDate descending
                             select new CatererReviewRow(rv.RequestId, rv.Rating, rv.Comment, rv.CreatedDate))
                            .ToListAsync();
        double? average = reviews.Count > 0 ? reviews.Average(r => r.Rating) : null;
        return (reviews, average);
    }
}
