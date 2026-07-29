using System.Text.RegularExpressions;
using CanteenManagement.Shared.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace CanteenManagement.Tests;

// Boots the real Client app but swaps the MySQL DbContext for a shared in-memory SQLite one,
// and runs in a non-Development environment so the dev seeder does not fire.
public sealed class TestAppFactory : WebApplicationFactory<Program>
{
    private readonly SqliteConnection _conn = new("DataSource=:memory:");

    public TestAppFactory() => _conn.Open();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureServices(services =>
        {
            // Remove AppDbContext and every AppDbContext-typed registration — including EF 9's
            // IDbContextOptionsConfiguration<AppDbContext>, which otherwise keeps the MySQL provider
            // configured alongside SQLite ("only a single database provider can be registered").
            var remove = services.Where(d =>
                d.ServiceType == typeof(AppDbContext) ||
                (d.ServiceType.IsGenericType && d.ServiceType.GenericTypeArguments.Contains(typeof(AppDbContext)))).ToList();
            foreach (var d in remove) services.Remove(d);

            // Mirror the app: a factory over the shared SQLite connection plus a scoped context from it.
            services.AddDbContextFactory<AppDbContext>(o => o.UseSqlite(_conn));
            services.AddScoped<AppDbContext>(sp =>
                sp.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContext());
        });
    }

    public void Seed(Action<AppDbContext> seed)
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Database.EnsureCreated();
        seed(db);
    }

    public T WithScope<T>(Func<AppDbContext, T> work)
    {
        using var scope = Services.CreateScope();
        return work(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    public HttpClient NewClient() => CreateClient(new WebApplicationFactoryClientOptions
    {
        AllowAutoRedirect = false,
        HandleCookies = true,
    });

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) _conn.Dispose();
    }
}

// HTTP helpers for the antiforgery-protected static-SSR form endpoints.
public static class HttpHelpers
{
    public static async Task<string> TokenFrom(HttpClient client, string pageUrl)
    {
        var html = await client.GetStringAsync(pageUrl);
        var m = Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"");
        return m.Groups[1].Value;
    }

    public static async Task<HttpResponseMessage> PostForm(HttpClient client, string tokenPageUrl, string postUrl,
        Dictionary<string, string> fields)
    {
        fields["__RequestVerificationToken"] = await TokenFrom(client, tokenPageUrl);
        return await client.PostAsync(postUrl, new FormUrlEncodedContent(fields));
    }

    public static Task<HttpResponseMessage> Login(HttpClient client, string username, string password) =>
        PostForm(client, "/login", "/auth/login", new() { ["username"] = username, ["password"] = password });
}
