using System.Globalization;
using System.Security.Claims;
using CanteenManagement.Client.Features.Auth;
using CanteenManagement.Shared.Domain;
using Microsoft.AspNetCore.Mvc;

namespace CanteenManagement.Client.Features.Admin;

public static class AdminEndpoints
{
    public static void MapAdminEndpoints(this WebApplication app)
    {
        var g = app.MapGroup("/admin").RequireAuthorization(p => p.RequireRole("Admin"));

        g.MapPost("/caterer/status", async (HttpContext http, ManageCaterersHandler h,
            [FromForm] int id, [FromForm] string action) =>
        {
            await h.ChangeStatusAsync(id, action, UserId(http));
            return Results.Redirect("/admin/caterers");
        });

        g.MapPost("/venue/save", async (HttpContext http, ManageVenuesHandler h,
            [FromForm] int id, [FromForm] string name, [FromForm] string location) =>
        {
            if (id == 0) await h.CreateAsync(name, location, http.User.Identity?.Name, UserId(http));
            else await h.UpdateAsync(id, name, location, UserId(http));
            return Results.Redirect("/admin/venues");
        });

        g.MapPost("/venue/delete", async (HttpContext http, ManageVenuesHandler h, [FromForm] int id) =>
        {
            await h.DeleteAsync(id, UserId(http));
            return Results.Redirect("/admin/venues");
        });

        g.MapPost("/employee/status", async (HttpContext http, ManageEmployeesHandler h,
            [FromForm] int userId, [FromForm] bool enable) =>
        {
            await h.SetAccountStatusAsync(userId, enable, UserId(http));
            return Results.Redirect("/admin/employees");
        });

        g.MapPost("/menu/create", async (HttpContext http, ManageMenusHandler h, [FromForm] string name) =>
        {
            await h.CreateMenuAsync(name, http.User.Identity?.Name, UserId(http));
            return Results.Redirect("/admin/menus");
        });

        g.MapPost("/menu/delete", async (HttpContext http, ManageMenusHandler h, [FromForm] int id) =>
        {
            await h.DeleteMenuAsync(id, UserId(http));
            return Results.Redirect("/admin/menus");
        });

        g.MapPost("/menutype/create", async (HttpContext http, ManageMenusHandler h,
            [FromForm] int menuId, [FromForm] string name) =>
        {
            await h.CreateMenuTypeAsync(menuId, name, http.User.Identity?.Name, UserId(http));
            return Results.Redirect("/admin/menus");
        });

        g.MapPost("/menutype/delete", async (HttpContext http, ManageMenusHandler h, [FromForm] int id) =>
        {
            await h.DeleteMenuTypeAsync(id, UserId(http));
            return Results.Redirect("/admin/menus");
        });

        g.MapPost("/menuitem/create", async (HttpContext http, ManageMenusHandler h,
            [FromForm] int menuTypeId, [FromForm] int catererId, [FromForm] string name,
            [FromForm] string? size, [FromForm] string price) =>
        {
            await h.CreateItemAsync(menuTypeId, catererId, name, size, ParsePrice(price), http.User.Identity?.Name, UserId(http));
            return Results.Redirect("/admin/menus");
        });

        g.MapPost("/menuitem/price", async (HttpContext http, ManageMenusHandler h,
            [FromForm] int id, [FromForm] string price) =>
        {
            await h.UpdateItemPriceAsync(id, ParsePrice(price), UserId(http));
            return Results.Redirect("/admin/menus");
        });

        g.MapPost("/menuitem/delete", async (HttpContext http, ManageMenusHandler h, [FromForm] int id) =>
        {
            await h.DeleteItemAsync(id, UserId(http));
            return Results.Redirect("/admin/menus");
        });

        g.MapPost("/approval", async (HttpContext http, MenuApprovalsHandler h,
            [FromForm] int id, [FromForm] string action, [FromForm] string? reason) =>
        {
            if (action == "approve") await h.ApproveAsync(id, UserId(http));
            else if (action == "reject") await h.RejectAsync(id, reason ?? "", UserId(http));
            return Results.Redirect("/admin/approvals");
        });

        g.MapPost("/workflow/save", async (HttpContext http, WorkflowSettings.WorkflowSettingsHandler h,
            [FromForm] string? designatedEmpNo, [FromForm] string? backupEmpNo, [FromForm] bool? reassignInFlight) =>
        {
            // An unchecked checkbox submits no field at all, so this must be optional.
            var outcome = await h.SetAsync(designatedEmpNo, backupEmpNo, reassignInFlight == true, UserId(http));
            return Results.Redirect($"/admin/workflow?msg={outcome}");
        });

        g.MapPost("/requests/reassign-hr", async (HttpContext http, AllRequests.AllRequestsHandler h,
            [FromForm] string requestId, [FromForm] string newHrEmpNo, [FromForm] string reason) =>
        {
            var outcome = await h.ReassignHrAsync(requestId, newHrEmpNo, reason, UserId(http));
            var msg = "Reassign" + outcome; // distinct from cancel tokens on the same page
            return Results.Redirect($"/admin/requests/view/{requestId}?Msg={msg}");
        });

        g.MapPost("/requests/reassign-lead", async (HttpContext http, AllRequests.AllRequestsHandler h,
            [FromForm] string requestId, [FromForm] string newLeadEmpNo, [FromForm] string reason) =>
        {
            var outcome = await h.ReassignLeadAsync(requestId, newLeadEmpNo, reason, UserId(http));
            return Results.Redirect($"/admin/requests/view/{requestId}?Msg=ReassignLead{outcome}");
        });
    }

    private static int? UserId(HttpContext http) =>
        int.TryParse(http.User.FindFirstValue(AppClaims.UserId), out var id) ? id : null;

    private static decimal ParsePrice(string price) =>
        decimal.TryParse(price, NumberStyles.Number, CultureInfo.InvariantCulture, out var p) ? p : 0m;
}
