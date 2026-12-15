namespace RoadRegistry.BackOffice.Bff.Authentication;

using System;

public static class BffAuthenticationDefaults
{
    public const string SessionScheme = "Session";
    public const string IdentityProviderScheme = "AcmIdm";

    /// <summary>The only claim in the cookie: which session it is. Who the user is, stays in the store.</summary>
    public const string SessionIdClaimType = "bff_sid";

    public const string LoginPath = "/api/auth/login";
    public const string CallbackPath = "/api/auth/callback";
    public const string LogoutPath = "/api/auth/logout";
    public const string UserPath = "/api/me";
    public const string HealthPath = "/health";

    /// <summary>
    /// On a 401 of the BFF itself: there is no session (any more). It tells the portal to send the user to the login
    /// page, and sets that 401 apart from one of the API behind the BFF, for which logging in again does not help.
    /// </summary>
    public const string NoSessionHeader = "X-Bff-Session";
    public const string NoSessionHeaderValue = "none";

    /// <summary>Used when ACM/IDM does not say how long a token lasts. Short on purpose: it only costs a renewal.</summary>
    public static readonly TimeSpan LifetimeWhenUnknown = TimeSpan.FromMinutes(5);

    /// <summary>A token that is about to end is treated as ended, so it does not end on its way to the API.</summary>
    public static readonly TimeSpan ExpirationMargin = TimeSpan.FromSeconds(60);
}
