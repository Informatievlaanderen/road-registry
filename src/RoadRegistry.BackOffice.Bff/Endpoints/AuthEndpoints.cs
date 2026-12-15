namespace RoadRegistry.BackOffice.Bff.Endpoints;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Authentication;
using Configuration;
using IdentityProvider;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;
using Sessions;

public sealed record UserResponse(IReadOnlyCollection<UserClaimResponse> Claims);

public sealed record UserClaimResponse(string Type, string Value);

public sealed record LogoutResponse(string? LogoutUrl);

internal static class AuthEndpoints
{
    // Claims that are about the ID token itself rather than about the user. The portal has no use for them, and one
    // of them - when the ID token ends - would be read by the portal as when the session ends.
    private static readonly HashSet<string> TokenClaimTypes = new(StringComparer.Ordinal)
    {
        "iss", "aud", "azp", "exp", "iat", "nbf", "jti", "nonce", "at_hash", "c_hash", "s_hash", "auth_time", "sid"
    };

    public static void MapAuthEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(BffAuthenticationDefaults.LoginPath, Login);
        endpoints.MapPost(BffAuthenticationDefaults.LogoutPath, Logout);
        endpoints.MapGet(BffAuthenticationDefaults.UserPath, GetUser);
        // CallbackPath is handled by the login handler itself, before routing.
    }

    /// <summary>
    /// Starts a login. The portal sends the browser here as a page navigation, not as a call from script: the answer
    /// is a redirect to ACM/IDM.
    /// </summary>
    private static IResult Login(string? returnTo, IOptions<PortalOptions> portalOptions)
    {
        var portal = portalOptions.Value;
        var returnPath = ReturnPath.OrDefault(returnTo, portal.DefaultReturnPath);

        return Results.Challenge(
            new AuthenticationProperties { RedirectUri = ReturnPath.Combine(portal.BaseUrl, returnPath) },
            [BffAuthenticationDefaults.IdentityProviderScheme]);
    }

    /// <summary>
    /// Ends the session here. The answer holds the address where the portal sends the browser next, to end the
    /// session at ACM/IDM as well.
    /// </summary>
    private static async Task<IResult> Logout(
        HttpContext httpContext,
        ISessionStore sessionStore,
        IIdentityProviderClient identityProvider)
    {
        var cancellationToken = httpContext.RequestAborted;
        var session = httpContext.GetSession()?.Session;
        if (session is not null)
        {
            // First of all: from here on the cookie stands for nothing, whatever happens next.
            await sessionStore.DeleteAsync(session.Id, cancellationToken);

            if (!string.IsNullOrEmpty(session.RefreshToken))
            {
                await identityProvider.RevokeAsync(session.RefreshToken, "refresh_token", cancellationToken);
            }

            await identityProvider.RevokeAsync(session.AccessToken, "access_token", cancellationToken);
        }

        await httpContext.SignOutAsync(BffAuthenticationDefaults.SessionScheme);

        return Results.Ok(new LogoutResponse(await identityProvider.GetEndSessionUrlAsync(cancellationToken)));
    }

    /// <summary>Who is logged in. The same shape as <c>security/user</c> of the API, which the portal already reads.</summary>
    private static IResult GetUser(HttpContext httpContext)
    {
        var session = httpContext.GetSession();
        if (session is null)
        {
            return Results.Unauthorized();
        }

        var claims = session.Session.Claims
            .Where(claim => !TokenClaimTypes.Contains(claim.Type))
            .Select(claim => new UserClaimResponse(claim.Type, claim.Value))
            .Append(new UserClaimResponse("exp", session.Stored.ExpiresAt.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)))
            .ToArray();

        httpContext.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new UserResponse(claims));
    }
}
