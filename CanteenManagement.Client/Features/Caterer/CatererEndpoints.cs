using System.Globalization;
using System.Security.Claims;
using CanteenManagement.Client.Features.Auth;
using Microsoft.AspNetCore.Mvc;

namespace CanteenManagement.Client.Features.Caterer;

public static class CatererEndpoints
{
    public static void MapCatererEndpoints(this WebApplication app)
    {
        var g = app.MapGroup("/caterer").RequireAuthorization(p => p.RequireRole("Caterer"));

        g.MapPost("/menuitem/add", async (HttpContext http, MyMenuHandler h,
            [FromForm] int menuTypeId, [FromForm] string name, [FromForm] string? size, [FromForm] string price) =>
        {
            if (CatererId(http) is not int cid) return Results.Forbid();
            await h.AddItemAsync(cid, menuTypeId, name, size, ParsePrice(price), http.User.Identity?.Name, UserId(http));
            return Results.Redirect("/caterer/menu");
        });

        g.MapPost("/menuitem/price", async (HttpContext http, MyMenuHandler h,
            [FromForm] int itemId, [FromForm] string price) =>
        {
            if (CatererId(http) is not int cid) return Results.Forbid();
            await h.EditPriceAsync(cid, itemId, ParsePrice(price), http.User.Identity?.Name, UserId(http));
            return Results.Redirect("/caterer/menu");
        });
    }

    // caterer_id comes from the signed-in principal, never from the request body.
    private static int? CatererId(HttpContext http) =>
        int.TryParse(http.User.FindFirstValue(AppClaims.CatererId), out var id) ? id : null;

    private static int? UserId(HttpContext http) =>
        int.TryParse(http.User.FindFirstValue(AppClaims.UserId), out var id) ? id : null;

    private static decimal ParsePrice(string price) =>
        decimal.TryParse(price, NumberStyles.Number, CultureInfo.InvariantCulture, out var p) ? p : 0m;
}
