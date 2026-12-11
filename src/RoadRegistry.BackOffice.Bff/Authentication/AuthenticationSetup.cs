namespace RoadRegistry.BackOffice.Bff.Authentication;

using System;
using Configuration;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

internal static class AuthenticationSetup
{
    public static IServiceCollection AddBffAuthentication(this IServiceCollection services)
    {
        services.AddSingleton<SessionCookieEvents>();
        services.AddSingleton<IdentityProviderEvents>();
        // Before AddOpenIdConnect: that one builds the http client for ACM/IDM out of what this one prepares.
        services.AddSingleton<IPostConfigureOptions<OpenIdConnectOptions>, IdentityProvider.TooManyRequestsRetrySetup>();

        services
            .AddAuthentication(options =>
            {
                options.DefaultScheme = BffAuthenticationDefaults.SessionScheme;
                options.DefaultChallengeScheme = BffAuthenticationDefaults.IdentityProviderScheme;
            })
            .AddCookie(BffAuthenticationDefaults.SessionScheme)
            .AddOpenIdConnect(BffAuthenticationDefaults.IdentityProviderScheme, _ => { });

        services
            .AddOptions<CookieAuthenticationOptions>(BffAuthenticationDefaults.SessionScheme)
            .Configure<IOptions<BffSessionOptions>>((options, sessionOptions) => ConfigureSessionCookie(options, sessionOptions.Value));

        services
            .AddOptions<OpenIdConnectOptions>(BffAuthenticationDefaults.IdentityProviderScheme)
            .Configure<IOptions<IdentityProviderOptions>>((options, identityProviderOptions) => ConfigureIdentityProvider(options, identityProviderOptions.Value));

        return services;
    }

    private static void ConfigureSessionCookie(CookieAuthenticationOptions options, BffSessionOptions session)
    {
        options.Cookie.Name = session.CookieName;
        // Not readable by script: a script injected into the portal cannot take the session elsewhere.
        options.Cookie.HttpOnly = true;
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        // Only sent with requests that start at the portal itself (or anything else below the same registrable
        // domain), never with one another site makes the browser do.
        options.Cookie.SameSite = SameSiteMode.Strict;
        options.Cookie.Path = "/";
        // No Domain: the cookie belongs to the host of the BFF alone, not to its sibling hosts.
        options.Cookie.Domain = null;
        options.Cookie.IsEssential = true;

        options.ExpireTimeSpan = session.Lifetime;
        // Moving the end of the session forward is done in SessionCookieEvents, together with the store.
        options.SlidingExpiration = false;
        options.EventsType = typeof(SessionCookieEvents);
    }

    private static void ConfigureIdentityProvider(OpenIdConnectOptions options, IdentityProviderOptions identityProvider)
    {
        options.SignInScheme = BffAuthenticationDefaults.SessionScheme;
        options.Authority = identityProvider.Authority;
        // Plain http only for an identity provider on this machine itself: the stand-in for ACM/IDM in local development.
        options.RequireHttpsMetadata = !(Uri.TryCreate(identityProvider.Authority, UriKind.Absolute, out var authority) && authority.IsLoopback);
        if (!string.IsNullOrWhiteSpace(identityProvider.MetadataAddress))
        {
            options.MetadataAddress = identityProvider.MetadataAddress;
        }

        options.ClientId = identityProvider.ClientId;
        options.ClientSecret = identityProvider.ClientSecret;
        // Otherwise every request to ACM/IDM tells it which library and version the BFF runs on.
        options.DisableTelemetry = true;

        // Authorization code flow with PKCE. The code comes back in the query string of a redirect, which is what
        // lets the cookies below be SameSite=Lax: they are sent along with a navigation, not with a form post from
        // ACM/IDM.
        options.ResponseType = OpenIdConnectResponseType.Code;
        options.ResponseMode = OpenIdConnectResponseMode.Query;
        options.UsePkce = true;
        options.CallbackPath = BffAuthenticationDefaults.CallbackPath;

        options.Scope.Clear();
        foreach (var scope in identityProvider.Scopes)
        {
            options.Scope.Add(scope);
        }

        // The tokens are needed in IdentityProviderEvents.TicketReceived, which moves them to the store.
        options.SaveTokens = true;
        options.GetClaimsFromUserInfoEndpoint = false;
        // Keep the claims as ACM/IDM names them ("given_name", "dv_wegenregister"): the portal and the API read those.
        options.MapInboundClaims = false;
        options.TokenValidationParameters.NameClaimType = "sub";

        // The cookies that tie the answer of ACM/IDM to the login that was started in this browser. They exist for
        // the duration of the login only and are sent to the callback alone.
        options.RemoteAuthenticationTimeout = TimeSpan.FromMinutes(10);
        options.CorrelationCookie.HttpOnly = true;
        options.CorrelationCookie.SecurePolicy = CookieSecurePolicy.Always;
        options.CorrelationCookie.SameSite = SameSiteMode.Lax;
        options.NonceCookie.HttpOnly = true;
        options.NonceCookie.SecurePolicy = CookieSecurePolicy.Always;
        options.NonceCookie.SameSite = SameSiteMode.Lax;

        options.EventsType = typeof(IdentityProviderEvents);
    }
}
