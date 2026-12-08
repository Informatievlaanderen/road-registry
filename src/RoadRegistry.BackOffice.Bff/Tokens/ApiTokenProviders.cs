namespace RoadRegistry.BackOffice.Bff.Tokens;

using System;
using System.IdentityModel.Tokens.Jwt;
using System.Linq;
using System.Security.Claims;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Api.Infrastructure.Authentication;
using Be.Vlaanderen.Basisregisters.Auth.AcmIdm;
using Configuration;
using IdentityProvider;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Sessions;

/// <summary>Makes the token the API accepts for the user of a session.</summary>
public interface IApiTokenProvider
{
    /// <param name="session">A session whose access token is still valid.</param>
    /// <returns><c>null</c> when no token can be had for this user.</returns>
    Task<ApiToken?> CreateAsync(BffSession session, CancellationToken cancellationToken);
}

/// <summary>
/// Builds the token the BackOffice API hands out itself today, after a login from the portal (its
/// <c>security/exchange</c> endpoint): the claims of the ID token plus the scopes that go with the roles of the user,
/// signed with the key the API validates with. Meant to go once ACM/IDM offers token exchange.
/// </summary>
public sealed class RoadRegistryJwtApiTokenProvider : IApiTokenProvider
{
    // The API reads this token from "Authorization: JwtBearer ...".
    public const string Scheme = "JwtBearer";

    private readonly RoadRegistryJwtOptions _options;
    private readonly TimeProvider _timeProvider;

    public RoadRegistryJwtApiTokenProvider(IOptions<ApiTokenOptions> options, TimeProvider timeProvider)
    {
        _options = options.Value.RoadRegistryJwt;
        _timeProvider = timeProvider;
    }

    public Task<ApiToken?> CreateAsync(BffSession session, CancellationToken cancellationToken)
    {
        var identity = new ClaimsIdentity();
        identity.AddClaims(session.Claims.Select(claim => new Claim(claim.Type, claim.Value, claim.ValueType)));

        var scopes = identity.Claims
            .Select(RoadRegistryClaim.ReadFrom)
            .Where(claim => claim is not null)
            .SelectMany(claim => RoadRegistryRoles.GetScopes(claim!.Role))
            .Distinct()
            .ToArray();
        foreach (var scope in scopes)
        {
            identity.AddClaim(new Claim(AcmIdmClaimTypes.Scope, scope));
        }

        // Never longer than the access token of ACM/IDM: once that has ended, ACM/IDM has to confirm the user again
        // (a renewal) before the BFF vouches for them once more.
        var now = _timeProvider.GetUtcNow();
        var expiresAt = now.AddMinutes(_options.ExpiresInMinutes);
        if (session.AccessTokenExpiresAt < expiresAt)
        {
            expiresAt = session.AccessTokenExpiresAt;
        }

        var tokenHandler = new JwtSecurityTokenHandler();
        var token = tokenHandler.CreateToken(new SecurityTokenDescriptor
        {
            Audience = _options.Audience,
            Issuer = _options.Issuer,
            Subject = identity,
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_options.SharedSigningKey)),
                SecurityAlgorithms.HmacSha256),
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = expiresAt.UtcDateTime
        });

        return Task.FromResult<ApiToken?>(new ApiToken(Scheme, tokenHandler.WriteToken(token), expiresAt));
    }
}

/// <summary>
/// Has ACM/IDM exchange the access token of the user for one meant for the API (RFC 8693). The API checks that token
/// at ACM/IDM itself, so a withdrawn user loses access there without the BFF being involved.
/// </summary>
public sealed class TokenExchangeApiTokenProvider : IApiTokenProvider
{
    public const string Scheme = "Bearer";

    private readonly IIdentityProviderClient _identityProvider;

    public TokenExchangeApiTokenProvider(IIdentityProviderClient identityProvider)
    {
        _identityProvider = identityProvider;
    }

    public async Task<ApiToken?> CreateAsync(BffSession session, CancellationToken cancellationToken)
    {
        var response = await _identityProvider.ExchangeAsync(session.AccessToken, cancellationToken);
        return response is null ? null : new ApiToken(Scheme, response.AccessToken, response.ExpiresAt);
    }
}
