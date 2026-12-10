namespace RoadRegistry.BackOffice.Bff.Tests.Infrastructure;

using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

public sealed record FakeUser(string Subject, string GivenName, string FamilyName, string TargetGroupCode, params string[] Roles)
{
    public static readonly FakeUser Editor = new("user-1", "Rita", "Wegbeheer", "GID", "DVWegenregister-editeerder:OVO002949");
    public static readonly FakeUser Admin = new("user-2", "Adam", "Beheerder", "GID", "DVWegenregister-admin:OVO002949");
}

/// <summary>
/// Stands in for ACM/IDM, at the other end of the calls the BFF makes itself: discovery, keys and the token endpoint.
/// What a browser would do at ACM/IDM - logging in - is <see cref="Authorize"/>.
/// </summary>
public sealed class FakeIdentityProvider : HttpMessageHandler
{
    public const string Authority = "https://idp.test/op";
    public const string ClientId = "bff-client";
    public const string ClientSecret = "bff-secret";

    private readonly RsaSecurityKey _signingKey = new(RSA.Create(2048)) { KeyId = "test-key" };
    private readonly ConcurrentDictionary<string, AuthorizationRequest> _codes = new();
    private readonly ConcurrentDictionary<string, FakeUser> _refreshTokens = new();
    private readonly TimeProvider _timeProvider;
    private int _counter;

    public FakeIdentityProvider(TimeProvider timeProvider)
    {
        _timeProvider = timeProvider;
    }

    public int AccessTokenLifetimeInSeconds { get; set; } = 3600;
    public bool AdvertiseRevocationEndpoint { get; set; }
    public bool IssueRefreshTokens { get; set; } = true;

    /// <summary>When set, the token endpoint answers with this status instead of doing its work.</summary>
    public HttpStatusCode? TokenEndpointFailure { get; set; }

    /// <summary>How long the token endpoint takes to answer a renewal, to let calls pile up behind it.</summary>
    public TimeSpan RefreshDelay { get; set; } = TimeSpan.Zero;

    /// <summary>How many of the next calls, whatever they are for, get a 429 for an answer.</summary>
    public int TooManyRequestsCount;

    /// <summary>The Retry-After header of those 429 answers, if any.</summary>
    public string? RetryAfter { get; set; }

    /// <summary>How many of the next calls to withdraw a token get a 503 for an answer.</summary>
    public int RevocationFailureCount;

    /// <summary>Every call, in order: the 429 answers included.</summary>
    public ConcurrentQueue<string> Calls { get; } = new();

    public ConcurrentQueue<IReadOnlyDictionary<string, string>> TokenRequests { get; } = new();
    public ConcurrentQueue<IReadOnlyDictionary<string, string>> RevocationRequests { get; } = new();

    public int RefreshCount => TokenRequests.Count(x => x["grant_type"] == "refresh_token");
    public int ExchangeCount => TokenRequests.Count(x => x["grant_type"] == "urn:ietf:params:oauth:grant-type:token-exchange");

    /// <summary>The user logs in at ACM/IDM, which then sends the browser back with a code.</summary>
    public Uri Authorize(Uri authorizeUrl, FakeUser user)
    {
        var query = QueryHelpers.ParseQuery(authorizeUrl.Query);
        var code = "code-" + Interlocked.Increment(ref _counter);
        _codes[code] = new AuthorizationRequest(
            user,
            query["redirect_uri"].ToString(),
            query["nonce"].ToString(),
            query["code_challenge"].ToString());

        return new Uri(QueryHelpers.AddQueryString(query["redirect_uri"].ToString(), new Dictionary<string, string?>
        {
            ["code"] = code,
            ["state"] = query["state"].ToString()
        }));
    }

    /// <summary>ACM/IDM withdraws every refresh token it handed out, as when the 8 hours of a login are over.</summary>
    public void WithdrawRefreshTokens()
    {
        _refreshTokens.Clear();
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var path = request.RequestUri!.AbsolutePath;
        Calls.Enqueue(path);
        if (Interlocked.Decrement(ref TooManyRequestsCount) >= 0)
        {
            var tooManyRequests = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
            if (RetryAfter is not null)
            {
                tooManyRequests.Headers.TryAddWithoutValidation("Retry-After", RetryAfter);
            }

            return tooManyRequests;
        }

        if (request.Method == HttpMethod.Get && path == "/op/.well-known/openid-configuration")
        {
            return Json(HttpStatusCode.OK, Discovery());
        }

        if (request.Method == HttpMethod.Get && path == "/op/v1/keys")
        {
            var jwk = JsonWebKeyConverter.ConvertFromRSASecurityKey(_signingKey);
            return Json(HttpStatusCode.OK, new { keys = new[] { new { kty = jwk.Kty, kid = jwk.Kid, use = "sig", alg = "RS256", n = jwk.N, e = jwk.E } } });
        }

        if (request.Method == HttpMethod.Post && path == "/op/v1/token")
        {
            var form = await ReadFormAsync(request, cancellationToken);
            TokenRequests.Enqueue(form);
            return await TokenAsync(form, cancellationToken);
        }

        if (request.Method == HttpMethod.Post && path == "/op/v1/revoke")
        {
            if (Interlocked.Decrement(ref RevocationFailureCount) >= 0)
            {
                return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
            }

            RevocationRequests.Enqueue(await ReadFormAsync(request, cancellationToken));
            return new HttpResponseMessage(HttpStatusCode.OK);
        }

        return new HttpResponseMessage(HttpStatusCode.NotFound);
    }

    private Dictionary<string, object> Discovery()
    {
        var discovery = new Dictionary<string, object>
        {
            ["issuer"] = Authority,
            ["authorization_endpoint"] = Authority + "/v1/auth",
            ["token_endpoint"] = Authority + "/v1/token",
            ["jwks_uri"] = Authority + "/v1/keys",
            ["end_session_endpoint"] = Authority + "/v1/logout",
            ["response_types_supported"] = new[] { "code" },
            ["subject_types_supported"] = new[] { "public" },
            ["id_token_signing_alg_values_supported"] = new[] { "RS256" }
        };
        if (AdvertiseRevocationEndpoint)
        {
            discovery["revocation_endpoint"] = Authority + "/v1/revoke";
        }

        return discovery;
    }

    private async Task<HttpResponseMessage> TokenAsync(IReadOnlyDictionary<string, string> form, CancellationToken cancellationToken)
    {
        if (TokenEndpointFailure is not null)
        {
            return new HttpResponseMessage(TokenEndpointFailure.Value);
        }

        if (form.GetValueOrDefault("client_id") != ClientId || form.GetValueOrDefault("client_secret") != ClientSecret)
        {
            return Json(HttpStatusCode.Unauthorized, new { error = "invalid_client" });
        }

        switch (form.GetValueOrDefault("grant_type"))
        {
            case "authorization_code":
                if (!_codes.TryRemove(form.GetValueOrDefault("code") ?? string.Empty, out var authorization)
                    || authorization.RedirectUri != form.GetValueOrDefault("redirect_uri")
                    || authorization.CodeChallenge != Challenge(form.GetValueOrDefault("code_verifier") ?? string.Empty))
                {
                    return Json(HttpStatusCode.BadRequest, new { error = "invalid_grant" });
                }

                return Json(HttpStatusCode.OK, Tokens(authorization.User, authorization.Nonce));

            case "refresh_token":
                if (RefreshDelay > TimeSpan.Zero)
                {
                    await Task.Delay(RefreshDelay, cancellationToken);
                }

                // A refresh token works once.
                if (!_refreshTokens.TryRemove(form.GetValueOrDefault("refresh_token") ?? string.Empty, out var user))
                {
                    return Json(HttpStatusCode.BadRequest, new { error = "invalid_request" });
                }

                return Json(HttpStatusCode.OK, Tokens(user, nonce: null));

            case "urn:ietf:params:oauth:grant-type:token-exchange":
                return Json(HttpStatusCode.OK, new Dictionary<string, object>
                {
                    ["access_token"] = "api-token-" + Interlocked.Increment(ref _counter),
                    ["issued_token_type"] = "urn:ietf:params:oauth:token-type:access_token",
                    ["token_type"] = "Bearer",
                    ["expires_in"] = AccessTokenLifetimeInSeconds
                });

            default:
                return Json(HttpStatusCode.BadRequest, new { error = "unsupported_grant_type" });
        }
    }

    private Dictionary<string, object> Tokens(FakeUser user, string? nonce)
    {
        var number = Interlocked.Increment(ref _counter);
        var tokens = new Dictionary<string, object>
        {
            ["access_token"] = "access-token-" + number,
            ["token_type"] = "Bearer",
            ["expires_in"] = AccessTokenLifetimeInSeconds,
            ["id_token"] = IdToken(user, nonce)
        };

        if (IssueRefreshTokens)
        {
            var refreshToken = "refresh-token-" + number;
            _refreshTokens[refreshToken] = user;
            tokens["refresh_token"] = refreshToken;
        }

        return tokens;
    }

    private string IdToken(FakeUser user, string? nonce)
    {
        var claims = new List<Claim>
        {
            new("sub", user.Subject),
            new("given_name", user.GivenName),
            new("family_name", user.FamilyName),
            new("vo_doelgroepcode", user.TargetGroupCode)
        };
        claims.AddRange(user.Roles.Select(role => new Claim("dv_wegenregister", role)));
        if (nonce is not null)
        {
            claims.Add(new Claim("nonce", nonce));
        }

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Authority,
            Audience = ClientId,
            Subject = new ClaimsIdentity(claims),
            IssuedAt = now,
            NotBefore = now,
            Expires = now.AddSeconds(AccessTokenLifetimeInSeconds),
            SigningCredentials = new SigningCredentials(_signingKey, SecurityAlgorithms.RsaSha256)
        });
    }

    private static string Challenge(string codeVerifier)
    {
        return WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(codeVerifier)));
    }

    private static async Task<IReadOnlyDictionary<string, string>> ReadFormAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = await request.Content!.ReadAsStringAsync(cancellationToken);
        return QueryHelpers.ParseQuery(body).ToDictionary(x => x.Key, x => x.Value.ToString());
    }

    private static HttpResponseMessage Json(HttpStatusCode statusCode, object body)
    {
        return new HttpResponseMessage(statusCode)
        {
            Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json")
        };
    }

    private sealed record AuthorizationRequest(FakeUser User, string RedirectUri, string Nonce, string CodeChallenge);
}
