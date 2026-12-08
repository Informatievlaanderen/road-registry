namespace RoadRegistry.BackOffice.Bff.Tests;

using System.Linq;
using System.Net;
using System.Net.Http;
using FluentAssertions;
using Infrastructure;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Net.Http.Headers;

public class LoginTests
{
    [Fact]
    public async Task Login_SendsTheBrowserToAcmIdm_WithAnAuthorizationCodeRequestWithPkce()
    {
        await using var host = await BffTestHost.StartAsync();
        var browser = host.CreateBrowser();

        var authorizeUrl = await browser.StartLoginAsync();

        authorizeUrl.GetLeftPart(UriPartial.Path).Should().Be(FakeIdentityProvider.Authority + "/v1/auth");
        var query = QueryHelpers.ParseQuery(authorizeUrl.Query);
        query["client_id"].ToString().Should().Be(FakeIdentityProvider.ClientId);
        query["response_type"].ToString().Should().Be("code");
        query["redirect_uri"].ToString().Should().Be(BffTestHost.BffBaseUrl + "/api/auth/callback");
        query["scope"].ToString().Split(' ').Should().BeEquivalentTo("openid", "profile", "vo", "dv_wegenregister", "offline_access");
        query["code_challenge_method"].ToString().Should().Be("S256");
        query["code_challenge"].ToString().Should().NotBeEmpty();
        query["state"].ToString().Should().NotBeEmpty();
        query["nonce"].ToString().Should().NotBeEmpty();
        // Nothing but what ACM/IDM asks for: no word about what the BFF is built with.
        query.Keys.Should().BeEquivalentTo(
            "client_id", "redirect_uri", "response_type", "scope", "code_challenge", "code_challenge_method", "nonce", "state");
        // The client secret is for the call the BFF makes itself, never for the browser.
        authorizeUrl.Query.Should().NotContain(FakeIdentityProvider.ClientSecret);
    }

    [Fact]
    public async Task Login_DoesNotStartASession()
    {
        await using var host = await BffTestHost.StartAsync();
        var browser = host.CreateBrowser();

        await browser.StartLoginAsync();

        browser.SessionCookie.Should().BeNull();
        host.Sessions.Count.Should().Be(0);
    }

    [Fact]
    public async Task Login_CookiesOfTheLoginItself_AreNotReadableByScriptAndOnlySentToTheCallback()
    {
        await using var host = await BffTestHost.StartAsync();
        var browser = host.CreateBrowser();

        await browser.StartLoginAsync();

        browser.ReceivedCookies.Should().NotBeEmpty();
        browser.ReceivedCookies.Should().AllSatisfy(cookie =>
        {
            cookie.HttpOnly.Should().BeTrue();
            cookie.Secure.Should().BeTrue();
            cookie.SameSite.Should().Be(SameSiteMode.Lax);
            cookie.Path.ToString().Should().Be("/api/auth/callback");
            cookie.Domain.HasValue.Should().BeFalse();
        });
    }

    [Fact]
    public async Task Callback_StartsASession_AndSendsTheBrowserBackToThePortal()
    {
        await using var host = await BffTestHost.StartAsync();
        var browser = host.CreateBrowser();

        var location = await browser.LoginAsync(returnTo: "/extracten/123?tab=upload");

        location.ToString().Should().Be(BffTestHost.PortalBaseUrl + "/extracten/123?tab=upload");
        host.Sessions.Count.Should().Be(1);
    }

    [Fact]
    public async Task Callback_SessionCookie_HasTheAttributesThatKeepItFromScriptsAndOtherSites()
    {
        await using var host = await BffTestHost.StartAsync();
        var browser = host.CreateBrowser();

        await browser.LoginAsync();

        var cookie = browser.SessionCookie;
        cookie.Should().NotBeNull();
        cookie!.HttpOnly.Should().BeTrue();
        cookie.Secure.Should().BeTrue();
        cookie.SameSite.Should().Be(SameSiteMode.Strict);
        cookie.Path.ToString().Should().Be("/");
        cookie.Domain.HasValue.Should().BeFalse();
        // It ends with the session instead of living as long as the browser stays open.
        cookie.Expires.Should().BeCloseTo(DateTimeOffset.UtcNow.AddMinutes(60), TimeSpan.FromMinutes(1));
    }

    [Fact]
    public async Task Callback_NothingTheBrowserReceives_ContainsAToken()
    {
        await using var host = await BffTestHost.StartAsync();
        var browser = host.CreateBrowser();

        var location = await browser.LoginAsync();
        using var user = await browser.CallAsync(HttpMethod.Get, "/api/me");
        var userBody = await user.Content.ReadAsStringAsync();

        // What ACM/IDM handed the BFF for this login.
        var stored = (await host.Sessions.GetAsync(SingleSessionId(host), CancellationToken.None))!.Session;
        var secrets = new[] { stored.AccessToken, stored.RefreshToken!, "eyJ" };

        foreach (var secret in secrets)
        {
            location.ToString().Should().NotContain(secret);
            userBody.Should().NotContain(secret);
            browser.ReceivedCookies.Should().AllSatisfy(cookie => cookie.Value.ToString().Should().NotContain(secret));
        }

        // The cookie is a reference to the session, whatever the session holds.
        browser.SessionCookie!.Value.Length.Should().BeLessThan(600);
    }

    [Theory]
    [InlineData("//evil.test")]
    [InlineData("/\\evil.test")]
    [InlineData("https://evil.test/")]
    [InlineData("evil.test")]
    [InlineData("/ok\\..\\evil")]
    [InlineData("/\t/evil.test")]
    [InlineData("")]
    public async Task Callback_WithAReturnToThatIsNotAPathOfThePortal_GoesToTheDefaultPage(string returnTo)
    {
        await using var host = await BffTestHost.StartAsync();
        var browser = host.CreateBrowser();

        var location = await browser.LoginAsync(returnTo: returnTo);

        location.ToString().Should().Be(BffTestHost.PortalBaseUrl + "/");
    }

    [Fact]
    public async Task Callback_WhenAcmIdmReportsAFailure_SendsTheBrowserToTheLoginPageOfThePortal()
    {
        await using var host = await BffTestHost.StartAsync();
        var browser = host.CreateBrowser();
        var authorizeUrl = await browser.StartLoginAsync();
        var state = QueryHelpers.ParseQuery(authorizeUrl.Query)["state"].ToString();

        using var callback = await browser.NavigateAsync($"/api/auth/callback?error=access_denied&state={Uri.EscapeDataString(state)}");

        callback.StatusCode.Should().Be(HttpStatusCode.Redirect);
        callback.Headers.Location!.ToString().Should().Be(BffTestHost.PortalBaseUrl + "/login?error=acmidm_login_failed");
        host.Sessions.Count.Should().Be(0);
    }

    [Fact]
    public async Task Callback_InABrowserThatDidNotStartTheLogin_IsRefused()
    {
        await using var host = await BffTestHost.StartAsync();
        var victim = host.CreateBrowser();
        var attacker = host.CreateBrowser();

        // The attacker logs in up to the point of returning, and has the victim's browser make the return.
        var authorizeUrl = await attacker.StartLoginAsync();
        var callbackUrl = host.IdentityProvider.Authorize(authorizeUrl, FakeUser.Admin);
        using var callback = await victim.NavigateAsync(callbackUrl.PathAndQuery);

        callback.Headers.Location!.ToString().Should().Be(BffTestHost.PortalBaseUrl + "/login?error=acmidm_login_failed");
        victim.SessionCookie.Should().BeNull();
        host.Sessions.Count.Should().Be(0);
    }

    [Fact]
    public async Task Callback_WithACodeThatWasUsedBefore_IsRefused()
    {
        await using var host = await BffTestHost.StartAsync();
        var browser = host.CreateBrowser();
        var authorizeUrl = await browser.StartLoginAsync();
        var callbackUrl = host.IdentityProvider.Authorize(authorizeUrl, FakeUser.Editor);
        (await browser.NavigateAsync(callbackUrl.PathAndQuery)).Dispose();

        var second = host.CreateBrowser();
        using var replay = await second.NavigateAsync(callbackUrl.PathAndQuery);

        second.SessionCookie.Should().BeNull();
        host.Sessions.Count.Should().Be(1);
    }

    internal static string SingleSessionId(BffTestHost host)
    {
        var field = typeof(Sessions.InMemorySessionStore).GetField("_sessions", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var sessions = (System.Collections.Concurrent.ConcurrentDictionary<string, Sessions.StoredSession>)field.GetValue(host.Sessions)!;
        return sessions.Keys.Single();
    }
}
