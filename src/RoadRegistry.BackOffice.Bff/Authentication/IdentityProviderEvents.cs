namespace RoadRegistry.BackOffice.Bff.Authentication;

using System;
using System.Globalization;
using System.Linq;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Configuration;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Sessions;

/// <summary>What happens when the user comes back from ACM/IDM.</summary>
public sealed class IdentityProviderEvents : OpenIdConnectEvents
{
    private readonly ISessionStore _sessionStore;
    private readonly BffSessionOptions _sessionOptions;
    private readonly PortalOptions _portalOptions;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<IdentityProviderEvents> _logger;

    public IdentityProviderEvents(
        ISessionStore sessionStore,
        IOptions<BffSessionOptions> sessionOptions,
        IOptions<PortalOptions> portalOptions,
        TimeProvider timeProvider,
        ILogger<IdentityProviderEvents> logger)
    {
        _sessionStore = sessionStore;
        _sessionOptions = sessionOptions.Value;
        _portalOptions = portalOptions.Value;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    /// <summary>
    /// The login succeeded and the handler is about to write the cookie. This is where the tokens are taken out of
    /// what would go into that cookie and put in the store instead; the cookie keeps the id of the session only.
    /// </summary>
    public override async Task TicketReceived(TicketReceivedContext context)
    {
        var principal = context.Principal;
        var properties = context.Properties;
        var accessToken = properties?.GetTokenValue("access_token");
        var subject = principal?.FindFirst("sub")?.Value;

        if (principal is null || properties is null || string.IsNullOrEmpty(accessToken) || string.IsNullOrEmpty(subject))
        {
            context.Fail("ACM/IDM answered without an access token or without a user.");
            return;
        }

        var now = _timeProvider.GetUtcNow();
        var session = new BffSession
        {
            Id = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32)),
            Subject = subject,
            Claims = principal.Claims.Select(claim => new SessionClaim(claim.Type, claim.Value, claim.ValueType)).ToArray(),
            AccessToken = accessToken,
            AccessTokenExpiresAt = ReadExpiresAt(properties!, now),
            RefreshToken = properties!.GetTokenValue("refresh_token"),
            CreatedAt = now
        };

        await _sessionStore.CreateAsync(session, now.Add(_sessionOptions.Lifetime), context.HttpContext.RequestAborted);

        context.Principal = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(BffAuthenticationDefaults.SessionIdClaimType, session.Id)],
            BffAuthenticationDefaults.SessionScheme));

        // New properties rather than the ones of the login: those hold the tokens.
        context.Properties = new AuthenticationProperties
        {
            // Persistent, so the cookie carries the end of the session rather than living as long as the browser.
            IsPersistent = true,
            RedirectUri = properties.RedirectUri
        };
    }

    /// <summary>
    /// The login did not succeed: the user cancelled, ACM/IDM refused, or the answer could not be matched to a login
    /// that was started here. The user goes back to the portal, which shows that logging in failed.
    /// </summary>
    public override Task RemoteFailure(RemoteFailureContext context)
    {
        _logger.LogWarning(context.Failure, "A login at ACM/IDM failed");

        context.Response.Redirect(ReturnPath.Combine(_portalOptions.BaseUrl, _portalOptions.LoginFailedPath));
        context.HandleResponse();
        return Task.CompletedTask;
    }

    private static DateTimeOffset ReadExpiresAt(AuthenticationProperties properties, DateTimeOffset now)
    {
        var expiresAt = properties.GetTokenValue("expires_at");
        return DateTimeOffset.TryParse(expiresAt, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed)
            ? parsed
            : now.Add(BffAuthenticationDefaults.LifetimeWhenUnknown);
    }
}
