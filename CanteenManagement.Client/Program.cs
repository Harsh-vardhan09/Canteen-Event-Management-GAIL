using CanteenManagement.Client.Components;
using CanteenManagement.Client.Features.Auth;
using CanteenManagement.Shared.Data;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// Factory so handlers can create a short-lived context per operation (avoids stale tracking
// and concurrent-use errors on long-lived interactive circuits). A scoped context sourced from
// the factory is also registered so static-SSR handlers keep working unchanged.
builder.Services.AddDbContextFactory<AppDbContext>(options =>
    options.UseMySql(builder.Configuration.GetConnectionString("CanteenDb"),
        new MySqlServerVersion(new Version(8, 0, 36))));
builder.Services.AddScoped<AppDbContext>(sp =>
    sp.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContext());

builder.Services.AddSingleton<CanteenManagement.Client.Features.Realtime.RequestChangeNotifier>();

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = "CanteenAuth";
        options.LoginPath = "/login";
        options.AccessDeniedPath = "/login";
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;
    });
builder.Services.AddAuthorizationBuilder()
    // Approving as a Lead requires the Lead role AND a grade above 4.
    .AddPolicy("CanApproveAsLead", p => p.RequireRole("Lead").RequireAssertion(ctx =>
        int.TryParse(ctx.User.FindFirst("grade")?.Value, out var g) && g > 4));
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<AuthenticationStateProvider, CookieAuthenticationStateProvider>();
builder.Services.AddScoped<AuthHandler>();
builder.Services.AddScoped<CanteenManagement.Client.Features.Admin.ManageCaterersHandler>();
builder.Services.AddScoped<CanteenManagement.Client.Features.Admin.ManageVenuesHandler>();
builder.Services.AddScoped<CanteenManagement.Client.Features.Admin.ManageEmployeesHandler>();
builder.Services.AddScoped<CanteenManagement.Client.Features.Admin.ManageMenusHandler>();
builder.Services.AddScoped<CanteenManagement.Client.Features.Admin.MenuApprovalsHandler>();
builder.Services.AddScoped<CanteenManagement.Client.Features.Caterer.MyMenuHandler>();
builder.Services.AddScoped<CanteenManagement.Client.Features.Requests.CreateRequest.CreateRequestHandler>();
builder.Services.AddScoped<CanteenManagement.Client.Features.Requests.MyRequests.MyRequestsHandler>();
builder.Services.AddScoped<CanteenManagement.Client.Features.Approvals.LeadQueue.LeadQueueHandler>();
builder.Services.AddScoped<CanteenManagement.Client.Features.Approvals.HrQueue.HrQueueHandler>();
builder.Services.AddScoped<CanteenManagement.Client.Features.Caterer.Orders.CatererOrdersHandler>();
builder.Services.AddScoped<CanteenManagement.Client.Features.Requests.Review.ReviewHandler>();
builder.Services.AddScoped<CanteenManagement.Client.Features.Dashboards.CatererHomeHandler>();
builder.Services.AddScoped<CanteenManagement.Client.Features.Admin.AllRequests.AllRequestsHandler>();
builder.Services.AddScoped<CanteenManagement.Client.Features.Admin.WorkflowSettings.WorkflowSettingsHandler>();
builder.Services.AddScoped<CanteenManagement.Client.Features.Admin.MisReports.MisReportsHandler>();
builder.Services.AddScoped<CanteenManagement.Client.Features.Admin.AuditTrail.AuditTrailHandler>();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    using var scope = app.Services.CreateScope();
    DbSeeder.Seed(scope.ServiceProvider.GetRequiredService<AppDbContext>());
}

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();

app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.MapStaticAssets();
app.MapAuthEndpoints();
CanteenManagement.Client.Features.Admin.AdminEndpoints.MapAdminEndpoints(app);
CanteenManagement.Client.Features.Caterer.CatererEndpoints.MapCatererEndpoints(app);
CanteenManagement.Client.Features.Approvals.ApprovalsEndpoints.MapApprovalsEndpoints(app);
CanteenManagement.Client.Features.Caterer.Orders.OrdersEndpoints.MapOrderEndpoints(app);
CanteenManagement.Client.Features.Requests.Review.ReviewEndpoints.MapReviewEndpoints(app);
CanteenManagement.Client.Features.Admin.AdminReportsEndpoints.MapAdminReportsEndpoints(app);
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();

// Exposed so the integration test project can boot the app with WebApplicationFactory<Program>.
public partial class Program;
