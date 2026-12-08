namespace RoadRegistry.BackOffice.Bff.Tokens;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Authentication;
using IdentityProvider;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.JsonWebTokens;
using Sessions;

public interface ISessionTokenService
{
    /// <summary>
    /// The token to send to the API for this session, renewed first when needed.
    /// </summary>
    /// <returns><c>null</c> when the session can no longer be used; it is gone by then and the user has to log in.</returns>
    /// <exception cref="IdentityProviderUnavailableException">ACM/IDM could not be asked. The session is left as it was.</exception>
    Task<ApiToken?> GetApiTokenAsync(string sessionId, CancellationToken cancellationToken);
}

public sealed class SessionTokenService : ISessionTokenService
{
    private readonly ISessionStore _sessionStore;
    private readonly IIdentityProviderClient _identityProvider;
    private readonly IApiTokenProvider _apiTokenProvider;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<SessionTokenService> _logger;
    private readonly KeyedLock _locks = new();

    public SessionTokenService(
        ISessionStore sessionStore,
        IIdentityProviderClient identityProvider,
        IApiTokenProvider apiTokenProvider,
        TimeProvider timeProvider,
        ILogger<SessionTokenService> logger)
    {
        _sessionStore = sessionStore;
        _identityProvider = identityProvider;
        _apiTokenProvider = apiTokenProvider;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<ApiToken?> GetApiTokenAsync(string sessionId, CancellationToken cancellationToken)
    {
        var stored = await _sessionStore.GetAsync(sessionId, cancellationToken);
        if (stored is null)
        {
            return null;
        }

        if (IsUsable(stored.Session.ApiToken?.ExpiresAt))
        {
            return stored.Session.ApiToken;
        }

        // One renewal per session at a time. A page of the portal fires several calls at once, and a refresh token of
        // ACM/IDM works exactly once: the second call to use it would be refused, and take the session with it.
        using (await _locks.AcquireAsync(sessionId, cancellationToken))
        {
            // Read again: the call that held the lock before this one has probably done the work already.
            stored = await _sessionStore.GetAsync(sessionId, cancellationToken);
            if (stored is null)
            {
                return null;
            }

            var session = stored.Session;
            if (IsUsable(session.ApiToken?.ExpiresAt))
            {
                return session.ApiToken;
            }

            if (!IsUsable(session.AccessTokenExpiresAt))
            {
                session = await RefreshAsync(session, cancellationToken);
                if (session is null)
                {
                    return null;
                }
            }

            var apiToken = await _apiTokenProvider.CreateAsync(session, cancellationToken);
            if (apiToken is null)
            {
                _logger.LogWarning("No API token could be had for the user of a session, the session is ended");
                await _sessionStore.DeleteAsync(sessionId, cancellationToken);
                return null;
            }

            return await _sessionStore.UpdateAsync(session with { ApiToken = apiToken }, cancellationToken)
                ? apiToken
                : null;
        }
    }

    private async Task<BffSession?> RefreshAsync(BffSession session, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(session.RefreshToken))
        {
            await _sessionStore.DeleteAsync(session.Id, cancellationToken);
            return null;
        }

        var response = await _identityProvider.RefreshAsync(session.RefreshToken, cancellationToken);
        if (response is null)
        {
            await _sessionStore.DeleteAsync(session.Id, cancellationToken);
            return null;
        }

        var refreshed = session with
        {
            AccessToken = response.AccessToken,
            AccessTokenExpiresAt = response.ExpiresAt,
            // ACM/IDM gives a new refresh token with every renewal and the old one is used up. Should it ever answer
            // without one, the old one is the only thing left to try next time.
            RefreshToken = response.RefreshToken ?? session.RefreshToken,
            ApiToken = null,
            Claims = ReadClaims(response.IdToken, session)
        };

        // Stored before anything else is done with it: the old refresh token no longer works, so losing the new one
        // here would end the session.
        return await _sessionStore.UpdateAsync(refreshed, cancellationToken) ? refreshed : null;
    }

    /// <summary>
    /// A renewal can come with a new ID token, in which the roles of the user are those of now rather than of the
    /// moment they logged in.
    /// </summary>
    private IReadOnlyList<SessionClaim> ReadClaims(string? idToken, BffSession session)
    {
        if (string.IsNullOrEmpty(idToken))
        {
            return session.Claims;
        }

        try
        {
            // Not validated again: it comes straight from ACM/IDM over TLS, in answer to a call with the client secret.
            var token = new JsonWebToken(idToken);
            if (!string.Equals(token.Subject, session.Subject, StringComparison.Ordinal))
            {
                _logger.LogWarning("A renewed ID token is for another user than the session, its claims are ignored");
                return session.Claims;
            }

            return token.Claims.Select(claim => new SessionClaim(claim.Type, claim.Value, claim.ValueType)).ToArray();
        }
        catch (Exception exception) when (exception is ArgumentException or Microsoft.IdentityModel.Tokens.SecurityTokenException)
        {
            _logger.LogWarning(exception, "A renewed ID token could not be read, the claims of the login are kept");
            return session.Claims;
        }
    }

    private bool IsUsable(DateTimeOffset? expiresAt)
    {
        return expiresAt is not null && expiresAt.Value - BffAuthenticationDefaults.ExpirationMargin > _timeProvider.GetUtcNow();
    }
}
