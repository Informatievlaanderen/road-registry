namespace RoadRegistry.BackOffice.Bff.Configuration;

using System;

/// <summary>Where the BFF itself is reachable.</summary>
public sealed class BffOptions
{
    public const string ConfigurationKey = "Bff";

    /// <summary>
    /// The public address of the BFF, e.g. <c>https://bff.wegen.vlaanderen.be</c>. The BFF sits behind a load balancer
    /// that ends TLS, so what it sees itself is plain http on an internal host; this is what the callback address sent
    /// to ACM/IDM is built from instead. Leave empty to use the address of the incoming request (local development).
    /// </summary>
    public string? PublicBaseUrl { get; set; }
}

/// <summary>The portal (the Vue application) this BFF serves.</summary>
public sealed class PortalOptions
{
    public const string ConfigurationKey = "Portal";

    /// <summary>The origin of the portal, e.g. <c>https://backoffice.wegen.vlaanderen.be</c>.</summary>
    public string BaseUrl { get; set; } = string.Empty;

    /// <summary>Where a user lands after logging in when no (valid) <c>returnTo</c> was given.</summary>
    public string DefaultReturnPath { get; set; } = "/";

    /// <summary>Where a user lands when the login at ACM/IDM did not succeed.</summary>
    public string LoginFailedPath { get; set; } = "/login?error=acmidm_login_failed";

    public string Origin => new Uri(BaseUrl).GetLeftPart(UriPartial.Authority);
}

/// <summary>The client of the BFF at ACM/IDM.</summary>
public sealed class IdentityProviderOptions
{
    public const string ConfigurationKey = "IdentityProvider";

    /// <summary>The issuer, e.g. <c>https://authenticatie.vlaanderen.be/op</c>.</summary>
    public string Authority { get; set; } = string.Empty;

    /// <summary>The discovery document. Leave empty for the OpenID Connect default below <see cref="Authority"/>.</summary>
    public string? MetadataAddress { get; set; }

    public string ClientId { get; set; } = string.Empty;
    public string ClientSecret { get; set; } = string.Empty;
    public string[] Scopes { get; set; } = [];

    /// <summary>Where ACM/IDM sends the user after logging out. Leave empty for the root of the portal.</summary>
    public string? PostLogoutRedirectUri { get; set; }

    public IdentityProviderRetryOptions Retry { get; set; } = new();
}

/// <summary>Trying a call to ACM/IDM again.</summary>
public sealed class IdentityProviderRetryOptions
{
    /// <summary>How many times a call is sent again when ACM/IDM answers 429 (too many requests). 0 switches it off.</summary>
    public int MaxRetries { get; set; } = 3;

    /// <summary>The wait before the first retry when ACM/IDM names none itself (Retry-After). It doubles with every retry.</summary>
    public int BaseDelayInMilliseconds { get; set; } = 500;

    /// <summary>The longest wait before a retry, also when ACM/IDM asks for more.</summary>
    public int MaxDelayInMilliseconds { get; set; } = 5000;

    /// <summary>
    /// How many times withdrawing a token at logout is tried again when it fails for another reason than ACM/IDM
    /// refusing it. The session at the BFF is gone by then, whatever comes of it.
    /// </summary>
    public int MaxRevocationRetries { get; set; } = 2;

    public TimeSpan BaseDelay => TimeSpan.FromMilliseconds(BaseDelayInMilliseconds);
    public TimeSpan MaxDelay => TimeSpan.FromMilliseconds(MaxDelayInMilliseconds);
}

public enum SessionStoreType
{
    DynamoDb,
    InMemory
}

public sealed class BffSessionOptions
{
    public const string ConfigurationKey = "Session";

    public string CookieName { get; set; } = "__session";

    /// <summary>
    /// How long a session lasts without activity. Every request moves the end of the session forward again; whatever
    /// is configured here, a session ends as soon as ACM/IDM no longer renews its tokens.
    /// </summary>
    public int LifetimeInMinutes { get; set; } = 60;

    public SessionStoreType Store { get; set; } = SessionStoreType.DynamoDb;
    public DynamoDbSessionStoreOptions DynamoDb { get; set; } = new();

    public TimeSpan Lifetime => TimeSpan.FromMinutes(LifetimeInMinutes);
}

public sealed class DynamoDbSessionStoreOptions
{
    public string TableName { get; set; } = string.Empty;
    public string Region { get; set; } = "eu-west-1";

    /// <summary>Only for a local DynamoDB.</summary>
    public string? ServiceUrl { get; set; }
}

public enum ApiTokenMode
{
    /// <summary>The BFF builds the token itself, the same one the API hands out today after a login.</summary>
    RoadRegistryJwt,

    /// <summary>The BFF exchanges the access token of the user at ACM/IDM for one meant for the API.</summary>
    TokenExchange
}

public sealed class ApiTokenOptions
{
    public const string ConfigurationKey = "ApiToken";

    public ApiTokenMode Mode { get; set; } = ApiTokenMode.RoadRegistryJwt;
    public RoadRegistryJwtOptions RoadRegistryJwt { get; set; } = new();
    public TokenExchangeOptions TokenExchange { get; set; } = new();
}

/// <summary>Must match the <c>OpenIdConnectOptions:Jwt*</c> settings of the BackOffice API, which validates the token.</summary>
public sealed class RoadRegistryJwtOptions
{
    public string SharedSigningKey { get; set; } = string.Empty;
    public string Issuer { get; set; } = string.Empty;
    public string Audience { get; set; } = string.Empty;
    public int ExpiresInMinutes { get; set; }
}

public sealed class TokenExchangeOptions
{
    /// <summary>The client id of the API at ACM/IDM. Either this or <see cref="Resource"/>.</summary>
    public string? Audience { get; set; }

    /// <summary>The registered address of the API at ACM/IDM. Either this or <see cref="Audience"/>.</summary>
    public string? Resource { get; set; }

    /// <summary>Space separated. Leave empty to have ACM/IDM decide from the access token of the user.</summary>
    public string? Scope { get; set; }
}

public sealed class PublicApiOptions
{
    public const string ConfigurationKey = "PublicApi";

    /// <summary>Where the calls of the portal are sent on to, e.g. <c>https://api.basisregisters.vlaanderen.be</c>.</summary>
    public string BaseUrl { get; set; } = string.Empty;

    /// <summary>
    /// The API key the BFF itself has at the public API, sent along with every call as <c>x-api-key</c>. All traffic of
    /// the portal reaches the public API from the BFF, so without a key of its own it runs into the rate limit for
    /// anonymous callers. One key per environment.
    /// </summary>
    public string? ApiKey { get; set; }

    /// <summary>The only paths that are sent on. Anything else is a 404: the BFF is not an open door to the API.</summary>
    public string[] AllowedPathPrefixes { get; set; } = [];

    public long MaxRequestBodySizeInBytes { get; set; } = 30 * 1024 * 1024;
}
