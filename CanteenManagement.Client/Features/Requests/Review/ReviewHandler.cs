using CanteenManagement.Shared.Common;
using CanteenManagement.Shared.Data;
using CanteenManagement.Shared.Domain;
using Microsoft.EntityFrameworkCore;

namespace CanteenManagement.Client.Features.Requests.Review;

public enum ReviewOutcome { Ok, NotEligible, AlreadyReviewed, NotCompleted, InvalidRating }

public class ReviewHandler(AppDbContext db)
{
    // For the form page: the request (if it's this initiator's) and any existing review.
    public async Task<(EventRequest? request, RequestReview? existing)> LoadAsync(string requestId, string empNo)
    {
        var req = await db.EventRequests.FirstOrDefaultAsync(r => r.RequestId == requestId && r.InitiatorEmpNo == empNo);
        if (req is null) return (null, null);
        var review = await db.RequestReviews.FirstOrDefaultAsync(r => r.RequestId == requestId);
        return (req, review);
    }

    public async Task<ReviewOutcome> SubmitAsync(string requestId, string empNo, int? actingUserId, int rating, string? comment)
    {
        if (rating < 1 || rating > 5) return ReviewOutcome.InvalidRating;

        var req = await db.EventRequests.FirstOrDefaultAsync(r => r.RequestId == requestId);
        if (req is null || req.InitiatorEmpNo != empNo) return ReviewOutcome.NotEligible;
        if (req.Status != RequestStatus.Completed) return ReviewOutcome.NotCompleted;
        if (await db.RequestReviews.AnyAsync(r => r.RequestId == requestId)) return ReviewOutcome.AlreadyReviewed;

        db.RequestReviews.Add(new RequestReview
        {
            RequestId = requestId,
            Rating = (byte)rating,
            Comment = string.IsNullOrWhiteSpace(comment) ? null : comment.Trim(),
            CreatedBy = empNo,
            CreatedDate = DateTime.Now,
        });
        db.AddAudit(actingUserId, "review.create", nameof(RequestReview), requestId, $"rating {rating}");

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // Unique constraint on request_id — a concurrent submit won the race.
            return ReviewOutcome.AlreadyReviewed;
        }
        return ReviewOutcome.Ok;
    }
}
