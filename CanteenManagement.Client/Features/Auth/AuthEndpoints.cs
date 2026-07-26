using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;

namespace CanteenManagement.Client.Features.Auth;

// Static SSR forms POST here; these handlers issue/clear the auth cookie and redirect (PRG).
// SignInAsync must run outside an interactive component, hence plain minimal-API endpoints.
public static class AuthEndpoints
{
    public static void MapAuthEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/auth");

        group.MapPost("/login", async (
            HttpContext http, AuthHandler handler,
            [FromForm] string username, [FromForm] string password) =>
        {
            var (principal, error) = await handler.LoginAsync(username, password);
            if (principal is null)
                return Results.Redirect($"/login?error={error}");

            await http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, principal);
            return Results.Redirect("/");
        });

        group.MapPost("/signup/employee", async (
            AuthHandler handler,
            [FromForm] string empNo, [FromForm] string empName,
            [FromForm] string username, [FromForm] string password) =>
        {
            var error = await handler.SignupEmployeeAsync(empNo, empName, username, password);
            return error is null
                ? Results.Redirect("/login?registered=1")
                : Results.Redirect($"/signup/employee?error={error}");
        });

        group.MapPost("/signup/caterer", async (
            AuthHandler handler,
            [FromForm] string catererName, [FromForm] string location,
            [FromForm] string email, [FromForm] string mobile,
            [FromForm] string username, [FromForm] string password) =>
        {
            var error = await handler.SignupCatererAsync(catererName, location, email, mobile, username, password);
            return error is null
                ? Results.Redirect("/login?pending=1")
                : Results.Redirect($"/signup/caterer?error={error}");
        });

        group.MapPost("/logout", async (HttpContext http) =>
        {
            await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return Results.Redirect("/login");
        });
    }
}
