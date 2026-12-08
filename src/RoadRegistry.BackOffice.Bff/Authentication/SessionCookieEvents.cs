namespace RoadRegistry.BackOffice.Bff.Authentication;

using System;
using System.Threading.Tasks;
using Configuration;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using Sessions;

/// <summary>
/// Turns the cookie of a request into the session it stands for. The cookie is only a reference: it is the store that
/// says whether there is a session, so a logout ends it at once, also for a copy of the cookie.
/// </summary>
public sealed class SessionCookieEvents : CookieAuthenticationEvents
{
    private readonly ISessionStore _sessionStore;
    private readonly BffSessionOptions _options;
    private readonly TimeProvider _timeProvider;

    public SessionCookieEvents(ISessionStore sessionStore, IOptions<BffSessionOptions> options, TimeProvider timeProvider)
    {
        _sessionStore = sessionStore;
        _options = options.Value;
        _timeProvider = timeProvider;
    }

    public override async Task ValidatePrincipal(CookieValidatePrincipalContext context)
    {
        var cancellationToken = context.HttpContext.RequestAborted;
        var sessionId = context.Principal?.FindFirst(BffAuthenticationDefaults.SessionIdClaimType)?.Value;
        var stored = string.IsNullOrEmpty(sessionId) ? null : await _sessionStore.GetAsync(sessionId, cancellationToken);

        if (stored is null)
        {
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync(BffAuthenticationDefaults.SessionScheme);
            return;
        }

        // Halfway through, the end of the session moves forward: in the store, and - by renewing it - in the cookie.
        // Not on every request, that would be a write to the store for every call of the portal.
        var now = _timeProvider.GetUtcNow();
        if (stored.ExpiresAt - now < _options.Lifetime / 2)
        {
            var expiresAt = now.Add(_options.Lifetime);
            if (await _sessionStore.ExtendAsync(stored.Session.Id, expiresAt, cancellationToken))
            {
                stored = stored with { ExpiresAt = expiresAt };
                context.ShouldRenew = true;
            }
        }

        context.HttpContext.Features.Set(new SessionFeature(stored));
    }

    // This is an API for a single page application: it answers with a status, the portal decides where the user goes.
    public override Task RedirectToLogin(RedirectContext<CookieAuthenticationOptions> context)
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return Task.CompletedTask;
    }

    public override Task RedirectToAccessDenied(RedirectContext<CookieAuthenticationOptions> context)
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    }
}
