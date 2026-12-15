namespace RoadRegistry.BackOffice.Bff.Tests;

using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using FluentAssertions;
using Infrastructure;
using Microsoft.AspNetCore.WebUtilities;

public class SessionTests
{
    [Fact]
    public async Task User_WithoutASession_Is401()
    {
        await using var host = await BffTestHost.StartAsync();
        var browser = host.CreateBrowser();

        using var response = await browser.CallAsync(HttpMethod.Get, "/api/me");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task User_WithASession_GivesTheClaimsThePortalReads()
    {
        await using var host = await BffTestHost.StartAsync();
        var browser = host.CreateBrowser();
        await browser.LoginAsync(FakeUser.Editor);

        using var response = await browser.CallAsync(HttpMethod.Get, "/api/me");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Headers.CacheControl!.NoStore.Should().BeTrue();
        var claims = await ReadClaimsAsync(response);
        claims.Should().Contain(("given_name", "Rita"));
        claims.Should().Contain(("family_name", "Wegbeheer"));
        claims.Should().Contain(("vo_doelgroepcode", "GID"));
        claims.Should().Contain(("dv_wegenregister", "DVWegenregister-editeerder:OVO002949"));
    }

    [Fact]
    public async Task User_LeavesOutWhatIsAboutTheIdTokenRatherThanTheUser_AndSaysWhenTheSessionEnds()
    {
        await using var host = await BffTestHost.StartAsync();
        var browser = host.CreateBrowser();
        await browser.LoginAsync();

        using var response = await browser.CallAsync(HttpMethod.Get, "/api/me");

        var claims = await ReadClaimsAsync(response);
        claims.Select(x => x.Type).Should().NotContain(["nonce", "aud", "iss", "iat", "nbf"]);
        var exp = claims.Where(x => x.Type == "exp").Should().ContainSingle().Subject;
        DateTimeOffset.FromUnixTimeSeconds(long.Parse(exp.Value))
            .Should().BeCloseTo(host.Time.GetUtcNow().AddMinutes(60), TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task Session_ThatIsNotUsedForItsWholeLifetime_HasEnded()
    {
        await using var host = await BffTestHost.StartAsync();
        var browser = host.CreateBrowser();
        await browser.LoginAsync();

        host.Time.Advance(TimeSpan.FromMinutes(61));
        using var response = await browser.CallAsync(HttpMethod.Get, "/api/me");

        // The cookie itself carries the same end, so a real browser has dropped it by now.
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Session_ThatIsGoneFromTheStore_TakesTheCookieAway()
    {
        await using var host = await BffTestHost.StartAsync();
        var browser = host.CreateBrowser();
        await browser.LoginAsync();

        await host.Sessions.DeleteAsync(LoginTests.SingleSessionId(host), CancellationToken.None);
        using var response = await browser.CallAsync(HttpMethod.Get, "/api/me");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        browser.SessionCookie.Should().BeNull("a cookie that stands for nothing is taken away");
    }

    [Fact]
    public async Task Session_ThatIsUsed_MovesItsEndForward()
    {
        await using var host = await BffTestHost.StartAsync();
        var browser = host.CreateBrowser();
        await browser.LoginAsync();
        var cookieAtLogin = browser.SessionCookie!.Value.ToString();

        // Past the half of its lifetime: this call moves the end to 60 minutes from now.
        host.Time.Advance(TimeSpan.FromMinutes(40));
        (await browser.CallAsync(HttpMethod.Get, "/api/me")).Dispose();
        // 80 minutes after the login, which would have been too late without that call.
        host.Time.Advance(TimeSpan.FromMinutes(40));
        using var response = await browser.CallAsync(HttpMethod.Get, "/api/me");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        browser.SessionCookie!.Value.ToString().Should().NotBe(cookieAtLogin, "the cookie is renewed along with the session");
    }

    [Fact]
    public async Task Session_ThatIsUsedInItsFirstHalf_IsNotWrittenAgain()
    {
        await using var host = await BffTestHost.StartAsync();
        var browser = host.CreateBrowser();
        await browser.LoginAsync();
        var cookiesAfterLogin = browser.ReceivedCookies.Count;

        host.Time.Advance(TimeSpan.FromMinutes(10));
        (await browser.CallAsync(HttpMethod.Get, "/api/me")).Dispose();

        browser.ReceivedCookies.Count.Should().Be(cookiesAfterLogin);
    }

    [Fact]
    public async Task Logout_EndsTheSession_AndTakesTheCookieAway()
    {
        await using var host = await BffTestHost.StartAsync();
        var browser = host.CreateBrowser();
        await browser.LoginAsync();

        using var response = await browser.CallAsync(HttpMethod.Post, "/api/auth/logout");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        host.Sessions.Count.Should().Be(0);
        browser.SessionCookie.Should().BeNull();
        var deleted = browser.ReceivedCookies.Last(x => x.Name == "__session");
        deleted.Expires.Should().BeBefore(DateTimeOffset.UtcNow);
    }

    [Fact]
    public async Task Logout_ACopyOfTheCookie_NoLongerWorks()
    {
        await using var host = await BffTestHost.StartAsync();
        var browser = host.CreateBrowser();
        await browser.LoginAsync();
        var stolenCookie = browser.SessionCookie!.Value.ToString();
        (await browser.CallAsync(HttpMethod.Post, "/api/auth/logout")).Dispose();

        var thief = host.CreateBrowser();
        using var user = await thief.SendAsync(HttpMethod.Get, "/api/me", request =>
        {
            request.Headers.Add("X-Requested-With", "XMLHttpRequest");
            request.Headers.Add("Cookie", "__session=" + stolenCookie);
        });
        using var api = await thief.SendAsync(HttpMethod.Get, "/v2/wegen/extracten", request =>
        {
            request.Headers.Add("X-Requested-With", "XMLHttpRequest");
            request.Headers.Add("Cookie", "__session=" + stolenCookie);
        });

        user.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        api.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        host.Api.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task Logout_TellsThePortalWhereToEndTheSessionAtAcmIdm_WithoutAnyToken()
    {
        await using var host = await BffTestHost.StartAsync();
        var browser = host.CreateBrowser();
        await browser.LoginAsync();

        using var response = await browser.CallAsync(HttpMethod.Post, "/api/auth/logout");

        var body = await response.Content.ReadAsStringAsync();
        var logoutUrl = new Uri(JsonDocument.Parse(body).RootElement.GetProperty("logoutUrl").GetString()!);
        logoutUrl.GetLeftPart(UriPartial.Path).Should().Be(FakeIdentityProvider.Authority + "/v1/logout");
        var query = QueryHelpers.ParseQuery(logoutUrl.Query);
        query.Keys.Should().BeEquivalentTo("client_id", "post_logout_redirect_uri");
        query["client_id"].ToString().Should().Be(FakeIdentityProvider.ClientId);
        query["post_logout_redirect_uri"].ToString().Should().Be(BffTestHost.PortalBaseUrl);
    }

    [Fact]
    public async Task Logout_WithoutASession_StillAnswersWithTheLogoutAddress()
    {
        await using var host = await BffTestHost.StartAsync();
        var browser = host.CreateBrowser();

        using var response = await browser.CallAsync(HttpMethod.Post, "/api/auth/logout");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).Should().Contain("/v1/logout");
    }

    [Fact]
    public async Task Logout_WithdrawsTheTokensAtAcmIdm_WhenAcmIdmOffersThat()
    {
        await using var host = await BffTestHost.StartAsync();
        host.IdentityProvider.AdvertiseRevocationEndpoint = true;
        var browser = host.CreateBrowser();
        await browser.LoginAsync();
        var session = (await host.Sessions.GetAsync(LoginTests.SingleSessionId(host), CancellationToken.None))!.Session;

        (await browser.CallAsync(HttpMethod.Post, "/api/auth/logout")).Dispose();

        host.IdentityProvider.RevocationRequests.Select(x => (x["token"], x["token_type_hint"])).Should().BeEquivalentTo(
        [
            (session.RefreshToken!, "refresh_token"),
            (session.AccessToken, "access_token")
        ]);
    }

    [Fact]
    public async Task Logout_WhenAcmIdmOffersNoWithdrawal_DoesNotAskForIt()
    {
        await using var host = await BffTestHost.StartAsync();
        var browser = host.CreateBrowser();
        await browser.LoginAsync();

        using var response = await browser.CallAsync(HttpMethod.Post, "/api/auth/logout");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        host.IdentityProvider.RevocationRequests.Should().BeEmpty();
    }

    private static async Task<(string Type, string Value)[]> ReadClaimsAsync(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.GetProperty("claims").EnumerateArray()
            .Select(x => (x.GetProperty("type").GetString()!, x.GetProperty("value").GetString()!))
            .ToArray();
    }
}
