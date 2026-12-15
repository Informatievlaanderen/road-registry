namespace RoadRegistry.BackOffice.Bff.Tests.Infrastructure;

using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using FluentAssertions;
using Microsoft.Net.Http.Headers;
using Security;

/// <summary>
/// What a browser does for the portal: keep the cookies it is given, send them back to the paths they are for, and
/// never follow a redirect by itself, so a test sees every step.
/// </summary>
public sealed class Browser
{
    private readonly BffTestHost _host;
    private readonly HttpClient _client;
    private readonly Dictionary<string, SetCookieHeaderValue> _cookies = new(StringComparer.Ordinal);

    public Browser(BffTestHost host, HttpClient client)
    {
        _host = host;
        _client = client;
    }

    public IReadOnlyDictionary<string, SetCookieHeaderValue> Cookies => _cookies;

    /// <summary>Every Set-Cookie the BFF ever sent this browser, in order.</summary>
    public List<SetCookieHeaderValue> ReceivedCookies { get; } = [];

    public SetCookieHeaderValue? SessionCookie => _cookies.GetValueOrDefault("__session");

    /// <summary>A call the way the script of the portal makes it.</summary>
    public Task<HttpResponseMessage> CallAsync(HttpMethod method, string path, HttpContent? content = null)
    {
        return SendAsync(method, path, request =>
        {
            request.Headers.Add(CrossSiteRequestProtectionMiddleware.RequiredHeader, "XMLHttpRequest");
            request.Headers.Add("Origin", BffTestHost.PortalBaseUrl);
            request.Content = content;
        });
    }

    /// <summary>A page navigation: no headers of the portal.</summary>
    public Task<HttpResponseMessage> NavigateAsync(string pathOrUrl)
    {
        return SendAsync(HttpMethod.Get, pathOrUrl, _ => { });
    }

    public async Task<HttpResponseMessage> SendAsync(HttpMethod method, string pathOrUrl, Action<HttpRequestMessage> configure)
    {
        var uri = new Uri(new Uri(BffTestHost.BffBaseUrl), pathOrUrl);
        using var request = new HttpRequestMessage(method, uri);
        configure(request);

        var cookies = _cookies.Values
            .Where(cookie => uri.AbsolutePath.StartsWith(cookie.Path.Value ?? "/", StringComparison.OrdinalIgnoreCase))
            .Select(cookie => $"{cookie.Name}={cookie.Value}")
            .ToArray();
        if (cookies.Length > 0)
        {
            request.Headers.Add("Cookie", string.Join("; ", cookies));
        }

        var response = await _client.SendAsync(request);

        if (response.Headers.TryGetValues("Set-Cookie", out var setCookies))
        {
            foreach (var cookie in SetCookieHeaderValue.ParseList(setCookies.ToList()))
            {
                ReceivedCookies.Add(cookie);
                var name = cookie.Name.ToString();
                if (cookie.Value.Length == 0 || cookie.Expires < DateTimeOffset.UtcNow)
                {
                    _cookies.Remove(name);
                }
                else
                {
                    _cookies[name] = cookie;
                }
            }
        }

        return response;
    }

    /// <summary>Logs in, all the way: to the BFF, on to ACM/IDM, back to the BFF.</summary>
    /// <returns>Where the browser is sent at the end.</returns>
    public async Task<Uri> LoginAsync(FakeUser? user = null, string? returnTo = null)
    {
        var authorizeUrl = await StartLoginAsync(returnTo);
        var callbackUrl = _host.IdentityProvider.Authorize(authorizeUrl, user ?? FakeUser.Editor);

        using var callback = await NavigateAsync(callbackUrl.PathAndQuery);
        callback.StatusCode.Should().Be(HttpStatusCode.Redirect);
        return callback.Headers.Location!;
    }

    public async Task<Uri> StartLoginAsync(string? returnTo = null)
    {
        var path = "/api/auth/login" + (returnTo is null ? string.Empty : "?returnTo=" + Uri.EscapeDataString(returnTo));
        using var login = await NavigateAsync(path);
        login.StatusCode.Should().Be(HttpStatusCode.Redirect);
        return login.Headers.Location!;
    }
}
