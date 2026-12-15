namespace RoadRegistry.BackOffice.Bff.Tests.Infrastructure;

using System.Collections.Generic;
using System.Net.Http;
using Authentication;
using Endpoints;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Sessions;

public sealed class TestTimeProvider : TimeProvider
{
    private DateTimeOffset _now = DateTimeOffset.UtcNow;

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan by) => _now = _now.Add(by);
}

/// <summary>The BFF as it runs for real, with ACM/IDM and the API replaced by fakes and time under control.</summary>
public sealed class BffTestHost : IAsyncDisposable
{
    public const string BffBaseUrl = "https://bff.test";
    public const string PortalBaseUrl = "https://portal.test";
    public const string JwtSigningKey = "a-shared-signing-key-of-at-least-32-bytes!";
    public const string JwtIssuer = "https://portal.test/issuer";
    public const string JwtAudience = "https://portal.test/audience";

    private readonly WebApplication _app;

    private BffTestHost(WebApplication app, TestTimeProvider time, FakeIdentityProvider identityProvider, FakeApi api)
    {
        _app = app;
        Time = time;
        IdentityProvider = identityProvider;
        Api = api;
    }

    public TestTimeProvider Time { get; }
    public FakeIdentityProvider IdentityProvider { get; }
    public FakeApi Api { get; }
    public InMemorySessionStore Sessions => (InMemorySessionStore)_app.Services.GetRequiredService<ISessionStore>();
    public IServiceProvider Services => _app.Services;

    public static Dictionary<string, string?> DefaultSettings() => new()
    {
        ["Bff:PublicBaseUrl"] = BffBaseUrl,
        ["Portal:BaseUrl"] = PortalBaseUrl,
        ["Portal:DefaultReturnPath"] = "/",
        ["Portal:LoginFailedPath"] = "/login?error=acmidm_login_failed",
        ["IdentityProvider:Authority"] = FakeIdentityProvider.Authority,
        ["IdentityProvider:ClientId"] = FakeIdentityProvider.ClientId,
        ["IdentityProvider:ClientSecret"] = FakeIdentityProvider.ClientSecret,
        ["IdentityProvider:Scopes:0"] = "openid",
        ["IdentityProvider:Scopes:1"] = "profile",
        ["IdentityProvider:Scopes:2"] = "vo",
        ["IdentityProvider:Scopes:3"] = "dv_wegenregister",
        ["IdentityProvider:Scopes:4"] = "offline_access",
        // No waiting in tests.
        ["IdentityProvider:Retry:BaseDelayInMilliseconds"] = "1",
        ["Session:Store"] = "InMemory",
        ["Session:LifetimeInMinutes"] = "60",
        ["ApiToken:Mode"] = "RoadRegistryJwt",
        ["ApiToken:RoadRegistryJwt:SharedSigningKey"] = JwtSigningKey,
        ["ApiToken:RoadRegistryJwt:Issuer"] = JwtIssuer,
        ["ApiToken:RoadRegistryJwt:Audience"] = JwtAudience,
        ["ApiToken:RoadRegistryJwt:ExpiresInMinutes"] = "30",
        ["PublicApi:BaseUrl"] = FakeApi.BaseUrl,
        ["PublicApi:ApiKey"] = ApiKey,
        ["PublicApi:AllowedPathPrefixes:0"] = "/v2/wegen",
        ["PublicApi:AllowedPathPrefixes:1"] = "/v3/wegen",
        ["PublicApi:AllowedPathPrefixes:2"] = "/v2/gemeenten",
        ["PublicApi:AllowedPathPrefixes:3"] = "/v2/tickets"
    };

    public const string ApiKey = "the-api-key-of-the-bff";

    public static async Task<BffTestHost> StartAsync(Action<Dictionary<string, string?>>? configure = null)
    {
        var settings = DefaultSettings();
        configure?.Invoke(settings);

        var time = new TestTimeProvider();
        var identityProvider = new FakeIdentityProvider(time);
        var api = new FakeApi();

        var app = Program.CreateApplication(["--environment=Testing"], builder =>
        {
            builder.Configuration.Sources.Clear();
            builder.Configuration.AddInMemoryCollection(settings);
            builder.WebHost.UseTestServer();

            builder.Services.AddSingleton<TimeProvider>(time);
            builder.Services.AddSingleton(new ApiProxyHttpClient(new HttpMessageInvoker(api)));
            builder.Services.PostConfigure<OpenIdConnectOptions>(
                BffAuthenticationDefaults.IdentityProviderScheme,
                options => options.BackchannelHttpHandler = identityProvider);
        });

        await app.StartAsync();
        app.GetTestServer().BaseAddress = new Uri(BffBaseUrl);

        return new BffTestHost(app, time, identityProvider, api);
    }

    public Browser CreateBrowser() => new(this, _app.GetTestServer().CreateClient());

    public async ValueTask DisposeAsync()
    {
        await _app.StopAsync();
        await _app.DisposeAsync();
    }
}
