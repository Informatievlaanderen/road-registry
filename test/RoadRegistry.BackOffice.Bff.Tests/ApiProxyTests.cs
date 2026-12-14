namespace RoadRegistry.BackOffice.Bff.Tests;

using System.IdentityModel.Tokens.Jwt;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using Configuration;
using Endpoints;
using FluentAssertions;
using Infrastructure;
using Microsoft.IdentityModel.Tokens;

public class ApiProxyTests
{
    [Fact]
    public async Task Call_WithoutASession_Is401_AndDoesNotReachTheApi()
    {
        await using var host = await BffTestHost.StartAsync();
        var browser = host.CreateBrowser();

        using var response = await browser.CallAsync(HttpMethod.Get, "/v2/wegen/extracten");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        // Tells the portal this 401 means "log in", and the browser lets script read it.
        response.Headers.GetValues("X-Bff-Session").Should().Equal("none");
        response.Headers.GetValues("Access-Control-Expose-Headers").Single().Should().Contain("X-Bff-Session");
        host.Api.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task Call_IsSentOnToTheApi_WithPathQueryAndBodyAsTheyWere()
    {
        await using var host = await BffTestHost.StartAsync();
        var browser = host.CreateBrowser();
        await browser.LoginAsync();

        using var response = await browser.CallAsync(
            HttpMethod.Post,
            "/v2/wegen/extracten/downloadaanvragen/percontour?informatief=true",
            new StringContent("{\"contour\":\"POLYGON\"}", Encoding.UTF8, "application/json"));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).Should().Be("{\"ok\":true}");
        var forwarded = host.Api.Requests.Should().ContainSingle().Subject;
        forwarded.Method.Should().Be(HttpMethod.Post);
        forwarded.Host.Should().Be("api.test");
        forwarded.PathAndQuery.Should().Be("/v2/wegen/extracten/downloadaanvragen/percontour?informatief=true");
        forwarded.Body.Should().Be("{\"contour\":\"POLYGON\"}");
        forwarded.Headers["Content-Type"].Should().StartWith("application/json");
    }

    [Fact]
    public async Task Call_GetsTheTokenOfTheUser_AndLosesWhatIsBetweenBrowserAndBff()
    {
        await using var host = await BffTestHost.StartAsync();
        var browser = host.CreateBrowser();
        await browser.LoginAsync();

        (await browser.SendAsync(HttpMethod.Get, "/v2/wegen/extracten", request =>
        {
            request.Headers.Add("X-Requested-With", "XMLHttpRequest");
            request.Headers.Add("Origin", BffTestHost.PortalBaseUrl);
            // Credentials a script in the portal might try to pass along itself.
            request.Headers.TryAddWithoutValidation("Authorization", "Bearer from-the-browser");
            request.Headers.Add("x-api-key", "from-the-browser");
        })).Dispose();

        var forwarded = host.Api.Requests.Should().ContainSingle().Subject;
        forwarded.Headers["Authorization"].Should().StartWith("JwtBearer ey");
        forwarded.Headers.Keys.Should().NotContain(["Cookie", "Origin"]);
        // The key of the BFF itself, whatever the browser sent.
        forwarded.Headers["x-api-key"].Should().Be(BffTestHost.ApiKey);
    }

    [Fact]
    public async Task Call_WithoutAnApiKeyConfigured_IsSentOnWithoutOne()
    {
        await using var host = await BffTestHost.StartAsync(settings => settings["PublicApi:ApiKey"] = "");
        var browser = host.CreateBrowser();
        await browser.LoginAsync();

        (await browser.SendAsync(HttpMethod.Get, "/v2/wegen/extracten", request =>
        {
            request.Headers.Add("X-Requested-With", "XMLHttpRequest");
            request.Headers.Add("x-api-key", "from-the-browser");
        })).Dispose();

        host.Api.Requests.Should().ContainSingle().Subject.Headers.Keys.Should().NotContain("x-api-key");
    }

    [Fact]
    public async Task Call_TheTokenIsOneTheApiAccepts_WithTheScopesOfTheRoleOfTheUser()
    {
        await using var host = await BffTestHost.StartAsync();
        var browser = host.CreateBrowser();
        await browser.LoginAsync(FakeUser.Editor);

        (await browser.CallAsync(HttpMethod.Get, "/v2/wegen/extracten")).Dispose();

        var jwt = host.Api.Requests.Single().Headers["Authorization"]["JwtBearer ".Length..];
        // Validated the way RoadRegistryTokenValidationParameters of the API does.
        var principal = new JwtSecurityTokenHandler { MapInboundClaims = false }.ValidateToken(jwt, new TokenValidationParameters
        {
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(BffTestHost.JwtSigningKey)),
            ValidateIssuer = true,
            ValidIssuer = BffTestHost.JwtIssuer,
            ValidateAudience = true,
            ValidAudience = BffTestHost.JwtAudience,
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromMinutes(5)
        }, out var token);

        principal.FindAll("scope").Select(x => x.Value).Should().BeEquivalentTo(
            "vo_info", "dv_wr_attribuutwaarden_beheer", "dv_wr_geschetsteweg_beheer", "dv_wr_ingemetenweg_beheer");
        principal.FindFirst("given_name")!.Value.Should().Be("Rita");
        principal.FindFirst("dv_wegenregister")!.Value.Should().Be("DVWegenregister-editeerder:OVO002949");
        token.ValidTo.Should().BeCloseTo(host.Time.GetUtcNow().UtcDateTime.AddMinutes(30), TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task Call_AnAdminGetsTheScopeForExceptions_WhichAnEditorDoesNot()
    {
        await using var host = await BffTestHost.StartAsync();
        var browser = host.CreateBrowser();
        await browser.LoginAsync(FakeUser.Admin);

        (await browser.CallAsync(HttpMethod.Get, "/v2/wegen/extracten")).Dispose();

        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(host.Api.Requests.Single().Headers["Authorization"]["JwtBearer ".Length..]);
        jwt.Claims.Where(x => x.Type == "scope").Select(x => x.Value).Should().BeEquivalentTo(
            "vo_info", "dv_wr_attribuutwaarden_beheer", "dv_wr_geschetsteweg_beheer", "dv_wr_ingemetenweg_beheer", "dv_wr_uitzonderingen");
    }

    [Fact]
    public async Task Call_AnswerOfTheApi_ComesBackWithItsStatusAndTheHeadersThePortalReads()
    {
        await using var host = await BffTestHost.StartAsync();
        host.Api.Respond = _ =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.Accepted);
            response.Headers.Location = new Uri("https://api.test/v2/tickets/5f0c");
            response.Headers.TryAddWithoutValidation("Set-Cookie", "api=1; Path=/");
            response.Headers.TryAddWithoutValidation("Access-Control-Allow-Origin", "*");
            return response;
        };
        var browser = host.CreateBrowser();
        await browser.LoginAsync();
        var cookiesBefore = browser.ReceivedCookies.Count;

        using var response = await browser.CallAsync(HttpMethod.Post, "/v2/wegen/extracten/abc/sluit");

        response.StatusCode.Should().Be(HttpStatusCode.Accepted);
        response.Headers.Location!.ToString().Should().Be("https://api.test/v2/tickets/5f0c");
        browser.ReceivedCookies.Count.Should().Be(cookiesBefore, "a cookie of the API is not for the browser");
        // Exactly one, that of the BFF: a second one from the API would make the browser refuse the answer.
        response.Headers.GetValues("Access-Control-Allow-Origin").Should().Equal(BffTestHost.PortalBaseUrl);
        response.Headers.GetValues("Access-Control-Expose-Headers").Single().Should().Contain("Location");
    }

    [Fact]
    public async Task Call_A401OfTheApi_ComesBackAsA401_WithoutTheNoSessionHeader()
    {
        await using var host = await BffTestHost.StartAsync();
        host.Api.Respond = _ => new HttpResponseMessage(HttpStatusCode.Unauthorized);
        var browser = host.CreateBrowser();
        await browser.LoginAsync();

        using var response = await browser.CallAsync(HttpMethod.Get, "/v2/wegen/extracten");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        // The session is fine: sending the user to the login page would bring them straight back to this 401.
        response.Headers.Contains("X-Bff-Session").Should().BeFalse();
    }

    [Theory]
    [InlineData("/v1/wegen/extracten")]
    [InlineData("/v2/adressen")]
    [InlineData("/v2/wegenregister")]
    [InlineData("/internal/health")]
    [InlineData("/")]
    public async Task Call_ToAPathThatIsNotOnTheList_Is404_AndDoesNotReachTheApi(string path)
    {
        await using var host = await BffTestHost.StartAsync();
        var browser = host.CreateBrowser();
        await browser.LoginAsync();

        using var response = await browser.CallAsync(HttpMethod.Get, path);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        host.Api.Requests.Should().BeEmpty();
    }

    [Theory]
    [InlineData("/v2/wegen", true)]
    [InlineData("/v2/wegen/extracten/1", true)]
    [InlineData("/V2/Wegen/extracten", true)]
    [InlineData("/v3/wegen/extracten", true)]
    [InlineData("/v2/gemeenten", true)]
    [InlineData("/v2/tickets/abc", true)]
    [InlineData("/v2/wegenregister", false)]
    [InlineData("/v2/wegen/../adressen", false)]
    [InlineData("/v2/wegen/..%2fadressen", false)]
    [InlineData("/v2/wegen/%2F..%2Fadressen", false)]
    [InlineData("/v2/wegen\\..\\adressen", false)]
    [InlineData("/v2/wegen/%5c..%5cadressen", false)]
    [InlineData("/api/me", false)]
    [InlineData("", false)]
    public void IsAllowed(string path, bool expected)
    {
        var options = new PublicApiOptions { AllowedPathPrefixes = ["/v2/wegen", "/v3/wegen", "/v2/gemeenten", "/v2/tickets"] };

        ApiProxy.IsAllowed(path, options).Should().Be(expected);
    }
}
