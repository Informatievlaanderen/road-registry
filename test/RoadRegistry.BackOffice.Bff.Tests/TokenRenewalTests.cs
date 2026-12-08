namespace RoadRegistry.BackOffice.Bff.Tests;

using System.Linq;
using System.Net;
using System.Net.Http;
using FluentAssertions;
using Infrastructure;

public class TokenRenewalTests
{
    [Fact]
    public async Task ApiToken_IsReused_ForAsLongAsItLasts()
    {
        await using var host = await BffTestHost.StartAsync();
        var browser = host.CreateBrowser();
        await browser.LoginAsync();

        (await browser.CallAsync(HttpMethod.Get, "/v2/wegen/extracten")).Dispose();
        host.Time.Advance(TimeSpan.FromMinutes(10));
        (await browser.CallAsync(HttpMethod.Get, "/v2/wegen/extracten")).Dispose();

        host.Api.Requests.Select(x => x.Headers["Authorization"]).Distinct().Should().ContainSingle();
        host.IdentityProvider.RefreshCount.Should().Be(0);
    }

    [Fact]
    public async Task ApiToken_ThatHasEnded_IsMadeAgain_WithoutAskingAcmIdmWhileItsOwnTokenStillLasts()
    {
        await using var host = await BffTestHost.StartAsync();
        var browser = host.CreateBrowser();
        await browser.LoginAsync();

        (await browser.CallAsync(HttpMethod.Get, "/v2/wegen/extracten")).Dispose();
        // The API token lasts 30 minutes, that of ACM/IDM 60.
        host.Time.Advance(TimeSpan.FromMinutes(35));
        using var response = await browser.CallAsync(HttpMethod.Get, "/v2/wegen/extracten");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        host.Api.Requests.Select(x => x.Headers["Authorization"]).Distinct().Should().HaveCount(2);
        host.IdentityProvider.RefreshCount.Should().Be(0);
    }

    [Fact]
    public async Task AccessToken_ThatHasEnded_IsRenewedAtAcmIdm_WithoutTheUserNoticing()
    {
        await using var host = await BffTestHost.StartAsync(settings => settings["Session:LifetimeInMinutes"] = "480");
        var browser = host.CreateBrowser();
        await browser.LoginAsync();
        var sessionId = LoginTests.SingleSessionId(host);
        var atLogin = (await host.Sessions.GetAsync(sessionId, CancellationToken.None))!.Session;

        host.Time.Advance(TimeSpan.FromMinutes(61));
        using var response = await browser.CallAsync(HttpMethod.Get, "/v2/wegen/extracten");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        host.IdentityProvider.RefreshCount.Should().Be(1);
        var refresh = host.IdentityProvider.TokenRequests.Single(x => x["grant_type"] == "refresh_token");
        refresh["refresh_token"].Should().Be(atLogin.RefreshToken);
        // The renewed tokens replace the old ones: the old refresh token works only once.
        var renewed = (await host.Sessions.GetAsync(sessionId, CancellationToken.None))!.Session;
        renewed.AccessToken.Should().NotBe(atLogin.AccessToken);
        renewed.RefreshToken.Should().NotBe(atLogin.RefreshToken);
    }

    [Fact]
    public async Task AccessToken_IsRenewedAgainAndAgain_EachTimeWithTheRefreshTokenOfTheTimeBefore()
    {
        await using var host = await BffTestHost.StartAsync(settings => settings["Session:LifetimeInMinutes"] = "480");
        var browser = host.CreateBrowser();
        await browser.LoginAsync();

        for (var hour = 0; hour < 3; hour++)
        {
            host.Time.Advance(TimeSpan.FromMinutes(61));
            using var response = await browser.CallAsync(HttpMethod.Get, "/v2/wegen/extracten");
            response.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        host.IdentityProvider.RefreshCount.Should().Be(3);
    }

    [Fact]
    public async Task AccessToken_CallsThatArriveTogether_RenewItOnce()
    {
        await using var host = await BffTestHost.StartAsync(settings => settings["Session:LifetimeInMinutes"] = "480");
        host.IdentityProvider.RefreshDelay = TimeSpan.FromMilliseconds(200);
        var browser = host.CreateBrowser();
        await browser.LoginAsync();
        host.Time.Advance(TimeSpan.FromMinutes(61));

        // A page of the portal that loads: several calls at once, all finding the token ended.
        var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => browser.CallAsync(HttpMethod.Get, "/v2/wegen/extracten")));

        responses.Select(x => x.StatusCode).Should().AllBeEquivalentTo(HttpStatusCode.OK);
        host.IdentityProvider.RefreshCount.Should().Be(1, "a refresh token works once: a second renewal with it would end the session");
        host.Api.Requests.Select(x => x.Headers["Authorization"]).Distinct().Should().ContainSingle();
    }

    [Fact]
    public async Task AccessToken_WhenAcmIdmRefusesToRenewIt_TheSessionEnds()
    {
        await using var host = await BffTestHost.StartAsync(settings => settings["Session:LifetimeInMinutes"] = "600");
        var browser = host.CreateBrowser();
        await browser.LoginAsync();
        host.Time.Advance(TimeSpan.FromMinutes(61));
        host.IdentityProvider.WithdrawRefreshTokens();

        using var response = await browser.CallAsync(HttpMethod.Get, "/v2/wegen/extracten");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        host.Api.Requests.Should().BeEmpty();
        host.Sessions.Count.Should().Be(0);
        browser.SessionCookie.Should().BeNull();
    }

    [Fact]
    public async Task AccessToken_WithoutARefreshToken_TheSessionEndsWithIt()
    {
        await using var host = await BffTestHost.StartAsync(settings => settings["Session:LifetimeInMinutes"] = "600");
        host.IdentityProvider.IssueRefreshTokens = false;
        var browser = host.CreateBrowser();
        await browser.LoginAsync();
        host.Time.Advance(TimeSpan.FromMinutes(61));

        using var response = await browser.CallAsync(HttpMethod.Get, "/v2/wegen/extracten");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        host.IdentityProvider.RefreshCount.Should().Be(0);
        host.Sessions.Count.Should().Be(0);
    }

    [Fact]
    public async Task AccessToken_WhenAcmIdmIsDown_TheCallFailsButTheSessionStays()
    {
        await using var host = await BffTestHost.StartAsync(settings => settings["Session:LifetimeInMinutes"] = "600");
        var browser = host.CreateBrowser();
        await browser.LoginAsync();
        host.Time.Advance(TimeSpan.FromMinutes(61));

        host.IdentityProvider.TokenEndpointFailure = HttpStatusCode.ServiceUnavailable;
        using var failed = await browser.CallAsync(HttpMethod.Get, "/v2/wegen/extracten");
        host.IdentityProvider.TokenEndpointFailure = null;
        using var retried = await browser.CallAsync(HttpMethod.Get, "/v2/wegen/extracten");

        failed.StatusCode.Should().Be(HttpStatusCode.BadGateway, "the user did nothing wrong, logging in again would not help");
        browser.SessionCookie.Should().NotBeNull();
        retried.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task TokenExchange_TheCallCarriesTheTokenAcmIdmExchangedForTheApi()
    {
        await using var host = await BffTestHost.StartAsync(settings =>
        {
            settings["ApiToken:Mode"] = "TokenExchange";
            settings["ApiToken:TokenExchange:Audience"] = "wr-api-client";
            settings["ApiToken:TokenExchange:Scope"] = "dv_wr_ingemetenweg_beheer";
        });
        var browser = host.CreateBrowser();
        await browser.LoginAsync();
        var session = (await host.Sessions.GetAsync(LoginTests.SingleSessionId(host), CancellationToken.None))!.Session;

        (await browser.CallAsync(HttpMethod.Get, "/v2/wegen/extracten")).Dispose();
        (await browser.CallAsync(HttpMethod.Get, "/v2/wegen/extracten")).Dispose();

        host.Api.Requests.Select(x => x.Headers["Authorization"]).Distinct().Should().ContainSingle()
            .Which.Should().StartWith("Bearer api-token-");
        host.IdentityProvider.ExchangeCount.Should().Be(1);
        var exchange = host.IdentityProvider.TokenRequests.Single(x => x["grant_type"].EndsWith("token-exchange"));
        exchange["subject_token"].Should().Be(session.AccessToken);
        exchange["subject_token_type"].Should().Be("urn:ietf:params:oauth:token-type:access_token");
        exchange["audience"].Should().Be("wr-api-client");
        exchange["scope"].Should().Be("dv_wr_ingemetenweg_beheer");
        exchange.Keys.Should().NotContain("resource");
    }

    [Fact]
    public async Task TokenExchange_AfterTheAccessTokenEnded_RenewsFirstAndExchangesTheNewOne()
    {
        await using var host = await BffTestHost.StartAsync(settings =>
        {
            settings["Session:LifetimeInMinutes"] = "480";
            settings["ApiToken:Mode"] = "TokenExchange";
            settings["ApiToken:TokenExchange:Resource"] = "https://api.test";
        });
        var browser = host.CreateBrowser();
        await browser.LoginAsync();
        (await browser.CallAsync(HttpMethod.Get, "/v2/wegen/extracten")).Dispose();

        host.Time.Advance(TimeSpan.FromMinutes(61));
        using var response = await browser.CallAsync(HttpMethod.Get, "/v2/wegen/extracten");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        host.IdentityProvider.RefreshCount.Should().Be(1);
        host.IdentityProvider.ExchangeCount.Should().Be(2);
        var renewed = (await host.Sessions.GetAsync(LoginTests.SingleSessionId(host), CancellationToken.None))!.Session;
        host.IdentityProvider.TokenRequests.Last(x => x["grant_type"].EndsWith("token-exchange"))["subject_token"].Should().Be(renewed.AccessToken);
    }
}
