using System.Security.Claims;
using CanteenManagement.Client.Features.Approvals;
using CanteenManagement.Client.Features.Auth;
using Microsoft.AspNetCore.Mvc;

namespace CanteenManagement.Client.Features.Caterer.Orders;

public static class OrdersEndpoints
{
    public static void MapOrderEndpoints(this WebApplication app)
    {
        var g = app.MapGroup("/caterer/orders").RequireAuthorization(p => p.RequireRole("Caterer"));

        g.MapPost("/accept", async (HttpContext http, CatererOrdersHandler h, [FromForm] string requestId) =>
        {
            if (CatererId(http) is not int cid) return Results.Forbid();
            var outcome = await h.AcceptAsync(requestId, cid, UserId(http));
            return Results.Redirect($"/caterer/orders?msg={Code(outcome)}");
        });

        g.MapPost("/decline", async (HttpContext http, CatererOrdersHandler h,
                [FromForm] string requestId, [FromForm] string? comment) =>
        {
            if (CatererId(http) is not int cid) return Results.Forbid();
            var outcome = await h.DeclineAsync(requestId, cid, UserId(http), comment);
            return Results.Redirect($"/caterer/orders?msg={Code(outcome)}");
        });

        g.MapPost("/advance", async (HttpContext http, CatererOrdersHandler h, [FromForm] string requestId) =>
        {
            if (CatererId(http) is not int cid) return Results.Forbid();
            var outcome = await h.AdvanceAsync(requestId, cid, UserId(http));
            return Results.Redirect($"/caterer/orders?msg={Code(outcome)}");
        });
    }

    private static int? CatererId(HttpContext http) =>
        int.TryParse(http.User.FindFirstValue(AppClaims.CatererId), out var id) ? id : null;

    private static int UserId(HttpContext http) =>
        int.TryParse(http.User.FindFirstValue(AppClaims.UserId), out var id) ? id : 0;

    private static string Code(DecisionOutcome o) => o switch
    {
        DecisionOutcome.Ok => "ok",
        DecisionOutcome.AlreadyDecided => "already",
        DecisionOutcome.CommentRequired => "comment",
        DecisionOutcome.Forbidden => "forbidden",
        _ => "notfound",
    };
}
