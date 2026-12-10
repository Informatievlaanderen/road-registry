namespace RoadRegistry.BackOffice.Bff.IdentityProvider;

using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Authentication;
using Configuration;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

public sealed record TokenResponse(string AccessToken, DateTimeOffset ExpiresAt, string? RefreshToken, string? IdToken);

/// <summary>ACM/IDM could not be reached or answered with something that is not an answer. Says nothing about the user.</summary>
public sealed class IdentityProviderUnavailableException : Exception
{
    public IdentityProviderUnavailableException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}

public interface IIdentityProviderClient
{
    /// <returns><c>null</c> when ACM/IDM refuses: the refresh token was used, withdrawn, or its 8 hours are over.</returns>
    Task<TokenResponse?> RefreshAsync(string refreshToken, CancellationToken cancellationToken);

    /// <returns><c>null</c> when ACM/IDM refuses to hand out a token for the API.</returns>
    Task<TokenResponse?> ExchangeAsync(string accessToken, CancellationToken cancellationToken);

    /// <summary>Withdraws a token, if ACM/IDM offers that. Never fails: a logout must not depend on it.</summary>
    Task RevokeAsync(string token, string tokenTypeHint, CancellationToken cancellationToken);

    /// <summary>The address to send the browser to, to end the session at ACM/IDM as well.</summary>
    Task<string?> GetEndSessionUrlAsync(CancellationToken cancellationToken);
}

/// <summary>
/// The calls to ACM/IDM that the login itself does not make. They use the discovery document and the http client of
/// the login handler, so there is one place that says where ACM/IDM is.
/// </summary>
public sealed class IdentityProviderClient : IIdentityProviderClient
{
    private const string TokenExchangeGrantType = "urn:ietf:params:oauth:grant-type:token-exchange";
    private const string AccessTokenType = "urn:ietf:params:oauth:token-type:access_token";

    private readonly IOptionsMonitor<OpenIdConnectOptions> _openIdConnectOptions;
    private readonly IdentityProviderOptions _options;
    private readonly ApiTokenOptions _apiTokenOptions;
    private readonly PortalOptions _portalOptions;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<IdentityProviderClient> _logger;

    public IdentityProviderClient(
        IOptionsMonitor<OpenIdConnectOptions> openIdConnectOptions,
        IOptions<IdentityProviderOptions> options,
        IOptions<ApiTokenOptions> apiTokenOptions,
        IOptions<PortalOptions> portalOptions,
        TimeProvider timeProvider,
        ILogger<IdentityProviderClient> logger)
    {
        _openIdConnectOptions = openIdConnectOptions;
        _options = options.Value;
        _apiTokenOptions = apiTokenOptions.Value;
        _portalOptions = portalOptions.Value;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public Task<TokenResponse?> RefreshAsync(string refreshToken, CancellationToken cancellationToken)
    {
        return RequestTokenAsync("refresh", new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["refresh_token"] = refreshToken
        }, cancellationToken);
    }

    public Task<TokenResponse?> ExchangeAsync(string accessToken, CancellationToken cancellationToken)
    {
        var exchange = _apiTokenOptions.TokenExchange;
        var parameters = new Dictionary<string, string>
        {
            ["grant_type"] = TokenExchangeGrantType,
            ["subject_token"] = accessToken,
            ["subject_token_type"] = AccessTokenType
        };

        if (!string.IsNullOrWhiteSpace(exchange.Audience))
        {
            parameters["audience"] = exchange.Audience;
        }

        if (!string.IsNullOrWhiteSpace(exchange.Resource))
        {
            parameters["resource"] = exchange.Resource;
        }

        if (!string.IsNullOrWhiteSpace(exchange.Scope))
        {
            parameters["scope"] = exchange.Scope;
        }

        return RequestTokenAsync("token exchange", parameters, cancellationToken);
    }

    public async Task RevokeAsync(string token, string tokenTypeHint, CancellationToken cancellationToken)
    {
        var retry = _options.Retry;
        for (var attempt = 0; attempt <= retry.MaxRevocationRetries; attempt++)
        {
            if (attempt > 0)
            {
                await Task.Delay(retry.BaseDelay * attempt, cancellationToken);
            }

            if (await TryRevokeAsync(token, tokenTypeHint, lastAttempt: attempt == retry.MaxRevocationRetries, cancellationToken))
            {
                return;
            }
        }
    }

    /// <returns><c>false</c> when it failed in a way that trying again may help.</returns>
    private async Task<bool> TryRevokeAsync(string token, string tokenTypeHint, bool lastAttempt, CancellationToken cancellationToken)
    {
        try
        {
            var (configuration, backchannel) = await GetConfigurationAsync(cancellationToken);
            // The documentation of ACM/IDM names no such endpoint. Should its discovery document ever offer one, it is used.
            var revocationEndpoint = configuration.RevocationEndpoint;
            if (string.IsNullOrEmpty(revocationEndpoint))
            {
                return true;
            }

            using var request = new HttpRequestMessage(HttpMethod.Post, revocationEndpoint)
            {
                Content = new FormUrlEncodedContent(WithClient(new Dictionary<string, string>
                {
                    ["token"] = token,
                    ["token_type_hint"] = tokenTypeHint
                }))
            };
            using var response = await backchannel.SendAsync(request, cancellationToken);
            if (response.IsSuccessStatusCode)
            {
                return true;
            }

            // A 4xx is ACM/IDM saying no to this request, which asking again does not change. A 429 has had its
            // retries already, in the http client. What is left to try again is ACM/IDM having a problem.
            var mayHelpToRetry = (int)response.StatusCode >= 500;
            if (!mayHelpToRetry || lastAttempt)
            {
                _logger.LogWarning("ACM/IDM answered {StatusCode} to withdrawing a {TokenType}", (int)response.StatusCode, tokenTypeHint);
            }

            return !mayHelpToRetry;
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            if (lastAttempt)
            {
                _logger.LogWarning(exception, "Withdrawing a {TokenType} at ACM/IDM failed", tokenTypeHint);
            }

            return false;
        }
    }

    public async Task<string?> GetEndSessionUrlAsync(CancellationToken cancellationToken)
    {
        string? endSessionEndpoint;
        try
        {
            var (configuration, _) = await GetConfigurationAsync(cancellationToken);
            endSessionEndpoint = configuration.EndSessionEndpoint;
        }
        catch (IdentityProviderUnavailableException exception)
        {
            _logger.LogWarning(exception, "The logout address of ACM/IDM is unknown, the user is only logged out of the portal");
            return null;
        }

        if (string.IsNullOrEmpty(endSessionEndpoint))
        {
            return null;
        }

        // ACM/IDM asks for the client and where to go next - not for the ID token - so nothing here is a secret and
        // the portal may see this address.
        return QueryHelpers.AddQueryString(endSessionEndpoint, new Dictionary<string, string?>
        {
            ["client_id"] = _options.ClientId,
            ["post_logout_redirect_uri"] = string.IsNullOrWhiteSpace(_options.PostLogoutRedirectUri)
                ? _portalOptions.BaseUrl.TrimEnd('/')
                : _options.PostLogoutRedirectUri
        });
    }

    private async Task<TokenResponse?> RequestTokenAsync(string purpose, Dictionary<string, string> parameters, CancellationToken cancellationToken)
    {
        var (configuration, backchannel) = await GetConfigurationAsync(cancellationToken);
        if (string.IsNullOrEmpty(configuration.TokenEndpoint))
        {
            throw new IdentityProviderUnavailableException("The discovery document of ACM/IDM has no token endpoint.");
        }

        HttpResponseMessage response;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, configuration.TokenEndpoint)
            {
                Content = new FormUrlEncodedContent(WithClient(parameters))
            };
            response = await backchannel.SendAsync(request, cancellationToken);
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            throw new IdentityProviderUnavailableException($"The {purpose} request to ACM/IDM failed.", exception);
        }

        using (response)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);

            // 400 and 401 are ACM/IDM saying no to this token or this client. Anything else is ACM/IDM having a problem.
            if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized)
            {
                _logger.LogInformation("ACM/IDM refused a {Purpose} request with {StatusCode}: {Error}",
                    purpose, (int)response.StatusCode, ReadError(body));
                return null;
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new IdentityProviderUnavailableException($"ACM/IDM answered {(int)response.StatusCode} to a {purpose} request.");
            }

            return ParseTokenResponse(purpose, body);
        }
    }

    private TokenResponse ParseTokenResponse(string purpose, string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;

            var accessToken = root.TryGetProperty("access_token", out var accessTokenElement) ? accessTokenElement.GetString() : null;
            if (string.IsNullOrEmpty(accessToken))
            {
                throw new IdentityProviderUnavailableException($"The answer of ACM/IDM to a {purpose} request has no access token.");
            }

            return new TokenResponse(
                accessToken,
                _timeProvider.GetUtcNow().Add(ReadLifetime(root)),
                root.TryGetProperty("refresh_token", out var refreshToken) ? refreshToken.GetString() : null,
                root.TryGetProperty("id_token", out var idToken) ? idToken.GetString() : null);
        }
        catch (JsonException exception)
        {
            throw new IdentityProviderUnavailableException($"The answer of ACM/IDM to a {purpose} request is not JSON.", exception);
        }
    }

    private static TimeSpan ReadLifetime(JsonElement root)
    {
        if (root.TryGetProperty("expires_in", out var expiresIn))
        {
            if (expiresIn.ValueKind == JsonValueKind.Number && expiresIn.TryGetInt64(out var seconds))
            {
                return TimeSpan.FromSeconds(seconds);
            }

            if (expiresIn.ValueKind == JsonValueKind.String && long.TryParse(expiresIn.GetString(), out seconds))
            {
                return TimeSpan.FromSeconds(seconds);
            }
        }

        return BffAuthenticationDefaults.LifetimeWhenUnknown;
    }

    private static string ReadError(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            return document.RootElement.TryGetProperty("error", out var error) ? error.ToString() : "(no error code)";
        }
        catch (JsonException)
        {
            return "(no error code)";
        }
    }

    private Dictionary<string, string> WithClient(Dictionary<string, string> parameters)
    {
        parameters["client_id"] = _options.ClientId;
        parameters["client_secret"] = _options.ClientSecret;
        return parameters;
    }

    private async Task<(OpenIdConnectConfiguration Configuration, HttpClient Backchannel)> GetConfigurationAsync(CancellationToken cancellationToken)
    {
        var options = _openIdConnectOptions.Get(BffAuthenticationDefaults.IdentityProviderScheme);
        if (options.ConfigurationManager is null)
        {
            throw new IdentityProviderUnavailableException("The login at ACM/IDM is not configured.");
        }

        try
        {
            return (await options.ConfigurationManager.GetConfigurationAsync(cancellationToken), options.Backchannel);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            throw new IdentityProviderUnavailableException("The discovery document of ACM/IDM could not be read.", exception);
        }
    }
}
