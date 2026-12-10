namespace RoadRegistry.BackOffice.Bff.IdentityProvider;

using System;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Authentication;
using Configuration;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

/// <summary>
/// Sends a call to ACM/IDM again when ACM/IDM answers that it gets too many (429). It sits in the http client of the
/// login handler, which every call to ACM/IDM goes through: reading the discovery document and the keys, trading the
/// code of a login for tokens, renewing and exchanging tokens, withdrawing them.
/// </summary>
internal sealed class TooManyRequestsRetryHandler : DelegatingHandler
{
    private readonly IdentityProviderRetryOptions _options;
    private readonly ILogger _logger;

    public TooManyRequestsRetryHandler(HttpMessageHandler innerHandler, IdentityProviderRetryOptions options, ILogger logger)
        : base(innerHandler)
    {
        _options = options;
        _logger = logger;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        for (var attempt = 0; ; attempt++)
        {
            // The bodies sent to ACM/IDM are forms held in memory, so the same request can be sent again as it is.
            var response = await base.SendAsync(request, cancellationToken);
            if (response.StatusCode != HttpStatusCode.TooManyRequests || attempt >= _options.MaxRetries)
            {
                return response;
            }

            var delay = GetDelay(response, attempt);
            response.Dispose();

            _logger.LogWarning(
                "ACM/IDM answered 429 to {Method} {Path}, trying again in {Delay} ms (retry {Retry} of {MaxRetries})",
                request.Method, request.RequestUri?.AbsolutePath, (int)delay.TotalMilliseconds, attempt + 1, _options.MaxRetries);

            await Task.Delay(delay, cancellationToken);
        }
    }

    private TimeSpan GetDelay(HttpResponseMessage response, int attempt)
    {
        // What ACM/IDM asks for, or else twice as long with every attempt. Never longer than the maximum: a user is
        // waiting for the answer.
        var retryAfter = response.Headers.RetryAfter;
        var delay = retryAfter?.Delta
                    ?? (retryAfter?.Date is { } date ? date - DateTimeOffset.UtcNow : (TimeSpan?)null)
                    ?? _options.BaseDelay * Math.Pow(2, attempt);

        if (delay < TimeSpan.Zero)
        {
            return TimeSpan.Zero;
        }

        return delay > _options.MaxDelay ? _options.MaxDelay : delay;
    }
}

/// <summary>
/// Puts <see cref="TooManyRequestsRetryHandler"/> in the http client of the login handler. Registered before the login
/// handler itself, so it runs before the handler builds its http client.
/// </summary>
internal sealed class TooManyRequestsRetrySetup : IPostConfigureOptions<OpenIdConnectOptions>
{
    private readonly IdentityProviderOptions _options;
    private readonly ILoggerFactory _loggerFactory;

    public TooManyRequestsRetrySetup(IOptions<IdentityProviderOptions> options, ILoggerFactory loggerFactory)
    {
        _options = options.Value;
        _loggerFactory = loggerFactory;
    }

    public void PostConfigure(string? name, OpenIdConnectOptions options)
    {
        if (name != BffAuthenticationDefaults.IdentityProviderScheme)
        {
            return;
        }

        options.BackchannelHttpHandler = new TooManyRequestsRetryHandler(
            options.BackchannelHttpHandler ?? new HttpClientHandler(),
            _options.Retry,
            _loggerFactory.CreateLogger<TooManyRequestsRetryHandler>());
    }
}
