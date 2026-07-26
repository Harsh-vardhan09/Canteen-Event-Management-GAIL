using System.Security.Claims;
using CanteenManagement.Client.Features.Auth;
using Microsoft.AspNetCore.Mvc;

namespace CanteenManagement.Client.Features.Requests.Review;

public static class ReviewEndpoints
{
    public static void MapReviewEndpoints(this WebApplication app)
    {
        app.MapPost("/requests/review", async (HttpContext http, ReviewHandler handler,
                [FromForm] string requestId, [FromForm] int rating, [FromForm] string? comment) =>
        {
            var empNo = http.User.FindFirstValue(AppClaims.EmpNo) ?? "";
            int? userId = int.TryParse(http.User.FindFirstValue(AppClaims.UserId), out var uid) ? uid : null;
            var outcome = await handler.SubmitAsync(requestId, empNo, userId, rating, comment);
            return outcome == ReviewOutcome.Ok
                ? Results.Redirect("/requests/mine")
                : Results.Redirect($"/requests/review/{requestId}?err={outcome}");
        }).RequireAuthorization(p => p.RequireRole("Employee", "Lead", "HR"));
    }
}
