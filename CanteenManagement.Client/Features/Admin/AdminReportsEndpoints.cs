using System.Security.Claims;
using CanteenManagement.Client.Features.Admin.AllRequests;
using CanteenManagement.Client.Features.Admin.MisReports;
using CanteenManagement.Client.Features.Auth;
using Microsoft.AspNetCore.Mvc;

namespace CanteenManagement.Client.Features.Admin;

public static class AdminReportsEndpoints
{
    public static void MapAdminReportsEndpoints(this WebApplication app)
    {
        var g = app.MapGroup("").RequireAuthorization(p => p.RequireRole("Admin"));

        g.MapPost("/admin/requests/cancel", async (HttpContext http, AllRequestsHandler handler,
                [FromForm] string requestId, [FromForm] string? reason) =>
        {
            int? uid = int.TryParse(http.User.FindFirstValue(AppClaims.UserId), out var u) ? u : null;
            var outcome = await handler.CancelAsync(requestId, reason ?? "", uid);
            return Results.Redirect($"/admin/requests/view/{requestId}?msg={outcome}");
        });

        g.MapGet("/admin/mis/export.xlsx", async (MisReportsHandler handler, DateOnly? from, DateOnly? to) =>
        {
            var report = await handler.GetReportAsync(from, to);
            return Results.File(handler.ToExcel(report),
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "mis-report.xlsx");
        });

        g.MapGet("/admin/mis/export.csv", async (MisReportsHandler handler, DateOnly? from, DateOnly? to) =>
        {
            var report = await handler.GetReportAsync(from, to);
            return Results.File(System.Text.Encoding.UTF8.GetBytes(handler.ToCsv(report)), "text/csv", "mis-report.csv");
        });
    }
}
