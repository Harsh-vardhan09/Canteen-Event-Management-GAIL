using System.Security.Claims;
using CanteenManagement.Client.Features.Approvals.HrQueue;
using CanteenManagement.Client.Features.Approvals.LeadQueue;
using CanteenManagement.Client.Features.Auth;
using CanteenManagement.Client.Features.Requests.MyRequests;
using Microsoft.AspNetCore.Mvc;

namespace CanteenManagement.Client.Features.Approvals;

public static class ApprovalsEndpoints
{
    public static void MapApprovalsEndpoints(this WebApplication app)
    {
        app.MapPost("/approvals/lead/decide", async (HttpContext http, LeadQueueHandler handler,
                [FromForm] string requestId, [FromForm] string action, [FromForm] string? comment) =>
        {
            var empNo = http.User.FindFirstValue(AppClaims.EmpNo) ?? "";
            var outcome = await handler.DecideAsync(requestId, empNo, UserId(http), action == "approve", comment);
            return Results.Redirect($"/approvals/lead?msg={Code(outcome)}");
        }).RequireAuthorization(p => p.RequireRole("Lead"));

        app.MapPost("/approvals/hr/decide", async (HttpContext http, HrQueueHandler handler,
                [FromForm] string requestId, [FromForm] string action, [FromForm] string? comment) =>
        {
            var empNo = http.User.FindFirstValue(AppClaims.EmpNo) ?? "";
            var outcome = await handler.DecideAsync(requestId, empNo, UserId(http), action == "approve", comment);
            return Results.Redirect($"/approvals/hr?msg={Code(outcome)}");
        }).RequireAuthorization(p => p.RequireRole("HR"));

        app.MapPost("/notifications/dismiss", async (HttpContext http, MyRequestsHandler handler) =>
        {
            var empNo = http.User.FindFirstValue(AppClaims.EmpNo) ?? "";
            await handler.DismissNotificationsAsync(empNo);
            return Results.Redirect("/requests/mine");
        }).RequireAuthorization();
    }

    private static int UserId(HttpContext http) =>
        int.TryParse(http.User.FindFirstValue(AppClaims.UserId), out var id) ? id : 0;

    private static string Code(DecisionOutcome o) => o switch
    {
        DecisionOutcome.Ok => "ok",
        DecisionOutcome.AlreadyDecided => "already",
        DecisionOutcome.CommentRequired => "comment",
        DecisionOutcome.Forbidden => "forbidden",
        DecisionOutcome.HrNotConfigured => "hrnotconfigured",
        _ => "notfound",
    };
}
