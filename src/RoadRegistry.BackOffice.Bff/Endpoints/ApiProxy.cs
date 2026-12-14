namespace RoadRegistry.BackOffice.Bff.Endpoints;

using System;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using Authentication;
using Configuration;
using IdentityProvider;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Sessions;
using Tokens;
using Yarp.ReverseProxy.Forwarder;

/// <summary>The http client the calls to the API go out with. A type of its own so a test can put another in its place.</summary>
public sealed class ApiProxyHttpClient : IDisposable
{
    public ApiProxyHttpClient(HttpMessageInvoker invoker)
    {
        Invoker = invoker;
    }

    public HttpMessageInvoker Invoker { get; }

    public static ApiProxyHttpClient Create()
    {
        return new ApiProxyHttpClient(new HttpMessageInvoker(new SocketsHttpHandler
        {
            // What comes back goes to the browser as it is: no following of redirects, no unpacking, and no cookie
            // jar that would mix the cookies of one user with the calls of another.
            UseProxy = false,
            AllowAutoRedirect = false,
            AutomaticDecompression = System.Net.DecompressionMethods.None,
            UseCookies = false,
            EnableMultipleHttp2Connections = true,
            ConnectTimeout = TimeSpan.FromSeconds(15)
        }));
    }

    public void Dispose()
    {
        Invoker.Dispose();
    }
}

internal static class ApiProxy
{
    private static readonly object ApiTokenKey = new();
    private static readonly object ApiKeyKey = new();

    public static void MapApiProxy(this IEndpointRouteBuilder endpoints)
    {
        // Everything that is not an endpoint of the BFF itself.
        endpoints.MapFallback(ForwardAsync);
    }

    private static async Task ForwardAsync(
        HttpContext httpContext,
        IHttpForwarder forwarder,
        ApiProxyHttpClient httpClient,
        ISessionTokenService tokenService,
        IOptions<PublicApiOptions> proxyOptions,
        ILoggerFactory loggerFactory)
    {
        var options = proxyOptions.Value;
        if (!IsAllowed(httpContext.Request.Path, options))
        {
            httpContext.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        var session = httpContext.GetSession();
        if (session is null)
        {
            RespondWithNoSession(httpContext);
            return;
        }

        ApiToken? apiToken;
        try
        {
            apiToken = await tokenService.GetApiTokenAsync(session.Session.Id, httpContext.RequestAborted);
        }
        catch (IdentityProviderUnavailableException exception)
        {
            // Not a 401: the user did nothing wrong and logging in again would not help.
            loggerFactory.CreateLogger(typeof(ApiProxy)).LogError(exception, "ACM/IDM could not be reached to renew the tokens of a session");
            httpContext.Response.StatusCode = StatusCodes.Status502BadGateway;
            return;
        }

        if (apiToken is null)
        {
            // The session ended while renewing it. Take the cookie away too, so the portal stops sending it.
            await httpContext.SignOutAsync(BffAuthenticationDefaults.SessionScheme);
            RespondWithNoSession(httpContext);
            return;
        }

        httpContext.Items[ApiTokenKey] = apiToken;
        httpContext.Items[ApiKeyKey] = options.ApiKey;
        await forwarder.SendAsync(
            httpContext,
            options.BaseUrl.TrimEnd('/'),
            httpClient.Invoker,
            ForwarderRequestConfig.Empty,
            ApiTransformer.Instance);
    }

    private static void RespondWithNoSession(HttpContext httpContext)
    {
        httpContext.Response.StatusCode = StatusCodes.Status401Unauthorized;
        httpContext.Response.Headers[BffAuthenticationDefaults.NoSessionHeader] = BffAuthenticationDefaults.NoSessionHeaderValue;
    }

    internal static bool IsAllowed(PathString path, PublicApiOptions options)
    {
        var value = path.Value;
        if (string.IsNullOrEmpty(value))
        {
            return false;
        }

        // The server has already resolved "." and ".." in the path. What is left of those, or of an encoded slash or
        // backslash, is an attempt to end up somewhere else at the API than the allowed path suggests.
        if (value.Contains("..", StringComparison.Ordinal)
            || value.Contains('\\')
            || value.Contains("%2f", StringComparison.OrdinalIgnoreCase)
            || value.Contains("%5c", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return options.AllowedPathPrefixes.Any(prefix => path.StartsWithSegments(prefix, StringComparison.OrdinalIgnoreCase));
    }

    private sealed class ApiTransformer : HttpTransformer
    {
        public static readonly ApiTransformer Instance = new();

        public override async ValueTask TransformRequestAsync(
            HttpContext httpContext,
            HttpRequestMessage proxyRequest,
            string destinationPrefix,
            CancellationToken cancellationToken)
        {
            await base.TransformRequestAsync(httpContext, proxyRequest, destinationPrefix, cancellationToken);

            // The session cookie is between the browser and the BFF, the API has no business with it.
            proxyRequest.Headers.Remove("Cookie");
            // Whatever the browser sent as credentials is replaced: the BFF decides who the call is from.
            proxyRequest.Headers.Remove("Authorization");
            proxyRequest.Headers.Remove("x-api-key");
            // Without an Origin the API does not answer with CORS headers of its own, next to those of the BFF.
            proxyRequest.Headers.Remove("Origin");
            // The host of the API, not that of the BFF.
            proxyRequest.Headers.Host = null;

            var apiToken = (ApiToken)httpContext.Items[ApiTokenKey]!;
            proxyRequest.Headers.Authorization = new AuthenticationHeaderValue(apiToken.Scheme, apiToken.Value);

            // The key of the BFF itself: it says which application calls, the token says which user.
            if (httpContext.Items[ApiKeyKey] is string apiKey && !string.IsNullOrWhiteSpace(apiKey))
            {
                proxyRequest.Headers.TryAddWithoutValidation("x-api-key", apiKey);
            }
        }

        public override async ValueTask<bool> TransformResponseAsync(
            HttpContext httpContext,
            HttpResponseMessage? proxyResponse,
            CancellationToken cancellationToken)
        {
            var result = await base.TransformResponseAsync(httpContext, proxyResponse, cancellationToken);

            var headers = httpContext.Response.Headers;
            headers.Remove("Set-Cookie");
            foreach (var header in headers.Keys.Where(key => key.StartsWith("Access-Control-", StringComparison.OrdinalIgnoreCase)).ToArray())
            {
                headers.Remove(header);
            }

            return result;
        }
    }
}
