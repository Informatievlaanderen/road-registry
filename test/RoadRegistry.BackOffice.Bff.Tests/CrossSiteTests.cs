namespace RoadRegistry.BackOffice.Bff.Tests;

using System.Linq;
using System.Net;
using System.Net.Http;
using FluentAssertions;
using Infrastructure;

public class CrossSiteTests
{
    [Fact]
    public async Task Call_WithoutTheHeaderOnlyThePortalCanAdd_IsRefused()
    {
        await using var host = await BffTestHost.StartAsync();
        var browser = host.CreateBrowser();
        await browser.LoginAsync();

        // What another site can make the browser do without asking first: a plain request, cookies included.
        using var user = await browser.SendAsync(HttpMethod.Get, "/api/me", _ => { });
        using var api = await browser.SendAsync(HttpMethod.Get, "/v2/wegen/extracten", _ => { });
        using var logout = await browser.SendAsync(HttpMethod.Post, "/api/auth/logout", _ => { });

        user.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        api.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        logout.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        host.Api.Requests.Should().BeEmpty();
        host.Sessions.Count.Should().Be(1, "another site must not be able to log the user out either");
    }

    [Theory]
    [InlineData("https://evil.test")]
    [InlineData("https://portal.test.evil.test")]
    [InlineData("http://portal.test")]
    [InlineData("null")]
    public async Task Call_FromAnotherOrigin_IsRefused(string origin)
    {
        await using var host = await BffTestHost.StartAsync();
        var browser = host.CreateBrowser();
        await browser.LoginAsync();

        using var response = await browser.SendAsync(HttpMethod.Post, "/v2/wegen/extracten/abc/sluit", request =>
        {
            request.Headers.Add("X-Requested-With", "XMLHttpRequest");
            request.Headers.Add("Origin", origin);
        });

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        host.Api.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task Call_ThatChangesSomething_MustSayWhereItComesFrom()
    {
        await using var host = await BffTestHost.StartAsync();
        var browser = host.CreateBrowser();
        await browser.LoginAsync();

        using var response = await browser.SendAsync(HttpMethod.Post, "/v2/wegen/extracten/abc/sluit", request =>
            request.Headers.Add("X-Requested-With", "XMLHttpRequest"));

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Preflight_FromThePortal_AllowsCallsWithTheSessionCookie()
    {
        await using var host = await BffTestHost.StartAsync();
        var browser = host.CreateBrowser();

        using var response = await browser.SendAsync(HttpMethod.Options, "/v2/wegen/extracten", request =>
        {
            request.Headers.Add("Origin", BffTestHost.PortalBaseUrl);
            request.Headers.Add("Access-Control-Request-Method", "POST");
            request.Headers.Add("Access-Control-Request-Headers", "content-type,x-requested-with");
        });

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        response.Headers.GetValues("Access-Control-Allow-Origin").Should().Equal(BffTestHost.PortalBaseUrl);
        response.Headers.GetValues("Access-Control-Allow-Credentials").Should().Equal("true");
        response.Headers.GetValues("Access-Control-Allow-Methods").Single().Should().Contain("POST");
        response.Headers.GetValues("Access-Control-Allow-Headers").Single().ToLowerInvariant().Should().Contain("x-requested-with");
    }

    [Fact]
    public async Task Preflight_FromAnotherSite_AllowsNothing()
    {
        await using var host = await BffTestHost.StartAsync();
        var browser = host.CreateBrowser();

        using var response = await browser.SendAsync(HttpMethod.Options, "/v2/wegen/extracten", request =>
        {
            request.Headers.Add("Origin", "https://evil.test");
            request.Headers.Add("Access-Control-Request-Method", "POST");
            request.Headers.Add("Access-Control-Request-Headers", "x-requested-with");
        });

        response.Headers.Contains("Access-Control-Allow-Origin").Should().BeFalse();
        response.Headers.Contains("Access-Control-Allow-Credentials").Should().BeFalse();
    }

    [Fact]
    public async Task Health_NeedsNothing()
    {
        await using var host = await BffTestHost.StartAsync();
        var browser = host.CreateBrowser();

        using var response = await browser.NavigateAsync("/health");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
