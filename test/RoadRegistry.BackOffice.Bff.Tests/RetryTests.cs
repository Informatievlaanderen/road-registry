namespace RoadRegistry.BackOffice.Bff.Tests;

using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Http;
using FluentAssertions;
using Infrastructure;

public class RetryTests
{
    [Fact]
    public async Task Login_WhenAcmIdmAnswersTooManyRequests_TriesAgain()
    {
        await using var host = await BffTestHost.StartAsync();
        var browser = host.CreateBrowser();
        // The very first calls: the discovery document, then the keys, then the code of the login.
        host.IdentityProvider.TooManyRequestsCount = 2;

        var location = await browser.LoginAsync();

        location.ToString().Should().Be(BffTestHost.PortalBaseUrl + "/");
        browser.SessionCookie.Should().NotBeNull();
        host.IdentityProvider.Calls.Take(3).Should().AllBe("/op/.well-known/openid-configuration");
    }

    [Fact]
    public async Task Renewal_WhenAcmIdmAnswersTooManyRequests_TriesAgain_AndTheUserNoticesNothing()
    {
        await using var host = await BffTestHost.StartAsync(settings => settings["Session:LifetimeInMinutes"] = "600");
        var browser = host.CreateBrowser();
        await browser.LoginAsync();
        host.Time.Advance(TimeSpan.FromMinutes(61));
        host.IdentityProvider.TooManyRequestsCount = 3;

        using var response = await browser.CallAsync(HttpMethod.Get, "/v2/wegen/extracten");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        host.IdentityProvider.Calls.Count(x => x == "/op/v1/token").Should().Be(1 + 3 + 1, "the login, three refused renewals and the one that got through");
        // The refused ones never reached the token endpoint, so the refresh token was used once.
        host.IdentityProvider.RefreshCount.Should().Be(1);
    }

    [Fact]
    public async Task Renewal_WhenAcmIdmKeepsAnsweringTooManyRequests_GivesUp_AndTheSessionStays()
    {
        await using var host = await BffTestHost.StartAsync(settings => settings["Session:LifetimeInMinutes"] = "600");
        var browser = host.CreateBrowser();
        await browser.LoginAsync();
        host.Time.Advance(TimeSpan.FromMinutes(61));
        host.IdentityProvider.TooManyRequestsCount = 100;

        using var failed = await browser.CallAsync(HttpMethod.Get, "/v2/wegen/extracten");
        host.IdentityProvider.TooManyRequestsCount = 0;
        using var later = await browser.CallAsync(HttpMethod.Get, "/v2/wegen/extracten");

        failed.StatusCode.Should().Be(HttpStatusCode.BadGateway);
        host.IdentityProvider.Calls.Count(x => x == "/op/v1/token").Should().Be(1 + 4 + 1, "the login, one try and three retries, and the call after");
        later.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Retry_WaitsAsLongAsAcmIdmAsks_ButNotLongerThanTheMaximum()
    {
        await using var host = await BffTestHost.StartAsync(settings =>
        {
            settings["Session:LifetimeInMinutes"] = "600";
            settings["IdentityProvider:Retry:MaxDelayInMilliseconds"] = "300";
        });
        var browser = host.CreateBrowser();
        await browser.LoginAsync();
        host.Time.Advance(TimeSpan.FromMinutes(61));
        host.IdentityProvider.TooManyRequestsCount = 1;
        host.IdentityProvider.RetryAfter = "3600";

        var stopwatch = Stopwatch.StartNew();
        using var response = await browser.CallAsync(HttpMethod.Get, "/v2/wegen/extracten");
        stopwatch.Stop();

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        stopwatch.ElapsedMilliseconds.Should().BeInRange(250, 10_000);
    }

    [Fact]
    public async Task Retry_CanBeSwitchedOff()
    {
        await using var host = await BffTestHost.StartAsync(settings =>
        {
            settings["Session:LifetimeInMinutes"] = "600";
            settings["IdentityProvider:Retry:MaxRetries"] = "0";
        });
        var browser = host.CreateBrowser();
        await browser.LoginAsync();
        host.Time.Advance(TimeSpan.FromMinutes(61));
        host.IdentityProvider.TooManyRequestsCount = 1;

        using var response = await browser.CallAsync(HttpMethod.Get, "/v2/wegen/extracten");

        response.StatusCode.Should().Be(HttpStatusCode.BadGateway);
    }

    [Fact]
    public async Task Logout_WhenWithdrawingATokenFails_TriesAgain()
    {
        await using var host = await BffTestHost.StartAsync();
        host.IdentityProvider.AdvertiseRevocationEndpoint = true;
        var browser = host.CreateBrowser();
        await browser.LoginAsync();
        host.IdentityProvider.RevocationFailureCount = 2;

        using var response = await browser.CallAsync(HttpMethod.Post, "/api/auth/logout");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        host.IdentityProvider.RevocationRequests.Select(x => x["token_type_hint"]).Should().BeEquivalentTo("refresh_token", "access_token");
    }

    [Fact]
    public async Task Logout_WhenWithdrawingKeepsFailing_TheUserIsLoggedOutAllTheSame()
    {
        await using var host = await BffTestHost.StartAsync();
        host.IdentityProvider.AdvertiseRevocationEndpoint = true;
        var browser = host.CreateBrowser();
        await browser.LoginAsync();
        host.IdentityProvider.RevocationFailureCount = 100;

        using var response = await browser.CallAsync(HttpMethod.Post, "/api/auth/logout");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        host.Sessions.Count.Should().Be(0);
        host.IdentityProvider.RevocationRequests.Should().BeEmpty();
        // Per token: one try and two retries.
        host.IdentityProvider.Calls.Count(x => x == "/op/v1/revoke").Should().Be(2 * 3);
        browser.SessionCookie.Should().BeNull();
    }
}