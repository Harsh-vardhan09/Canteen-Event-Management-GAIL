using System.Security.Claims;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Web;

namespace CanteenManagement.Client.Features.Auth;

// During static SSR / the prerender pass, HttpContext carries the cookie principal.
// For InteractiveServer pages the circuit has no HttpContext, so we persist the claims
// during prerender (PersistentComponentState) and rebuild the principal in the circuit.
public sealed class CookieAuthenticationStateProvider : AuthenticationStateProvider, IDisposable
{
    private static readonly ClaimsPrincipal Anonymous = new(new ClaimsIdentity());
    private const string StateKey = "auth.claims";

    private readonly PersistingComponentStateSubscription? _subscription;
    private readonly Task<AuthenticationState> _stateTask;

    public CookieAuthenticationStateProvider(PersistentComponentState state, IHttpContextAccessor accessor)
    {
        var httpUser = accessor.HttpContext?.User;
        if (httpUser?.Identity?.IsAuthenticated == true)
        {
            _stateTask = Task.FromResult(new AuthenticationState(httpUser));
            _subscription = state.RegisterOnPersisting(() =>
            {
                var claims = httpUser.Claims.Select(c => new ClaimRecord(c.Type, c.Value)).ToArray();
                state.PersistAsJson(StateKey, claims);
                return Task.CompletedTask;
            }, RenderMode.InteractiveServer);
        }
        else if (state.TryTakeFromJson<ClaimRecord[]>(StateKey, out var claims) && claims is not null)
        {
            var identity = new ClaimsIdentity(
                claims.Select(c => new Claim(c.Type, c.Value)),
                authenticationType: "Cookie",
                nameType: ClaimTypes.Name,
                roleType: ClaimTypes.Role);
            _stateTask = Task.FromResult(new AuthenticationState(new ClaimsPrincipal(identity)));
        }
        else
        {
            _stateTask = Task.FromResult(new AuthenticationState(Anonymous));
        }
    }

    public override Task<AuthenticationState> GetAuthenticationStateAsync() => _stateTask;

    public void Dispose() => _subscription?.Dispose();

    private sealed record ClaimRecord(string Type, string Value);
}
