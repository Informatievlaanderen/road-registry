namespace RoadRegistry.BackOffice.Bff;

using System;
using Amazon;
using Amazon.DynamoDBv2;
using Authentication;
using Configuration;
using Endpoints;
using IdentityProvider;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Security;
using Sessions;
using Tokens;

public static class BffStartup
{
    private const string CorsPolicy = "Portal";

    public static IServiceCollection AddBff(this IServiceCollection services, IConfiguration configuration)
    {
        AddOptions<BffOptions, BffOptionsValidator>(services, configuration, BffOptions.ConfigurationKey);
        AddOptions<PortalOptions, PortalOptionsValidator>(services, configuration, PortalOptions.ConfigurationKey);
        AddOptions<IdentityProviderOptions, IdentityProviderOptionsValidator>(services, configuration, IdentityProviderOptions.ConfigurationKey);
        AddOptions<BffSessionOptions, SessionOptionsValidator>(services, configuration, BffSessionOptions.ConfigurationKey);
        AddOptions<ApiTokenOptions, ApiTokenOptionsValidator>(services, configuration, ApiTokenOptions.ConfigurationKey);
        AddOptions<PublicApiOptions, PublicApiOptionsValidator>(services, configuration, PublicApiOptions.ConfigurationKey);

        services.TryAddSingleton(TimeProvider.System);

        AddSessionStore(services, configuration);

        services.AddBffAuthentication();
        services.AddSingleton<IIdentityProviderClient, IdentityProviderClient>();
        services.AddSingleton<IApiTokenProvider>(sp => sp.GetRequiredService<IOptions<ApiTokenOptions>>().Value.Mode switch
        {
            ApiTokenMode.TokenExchange => ActivatorUtilities.CreateInstance<TokenExchangeApiTokenProvider>(sp),
            _ => ActivatorUtilities.CreateInstance<RoadRegistryJwtApiTokenProvider>(sp)
        });
        services.AddSingleton<ISessionTokenService, SessionTokenService>();

        services.AddHttpForwarder();
        services.TryAddSingleton(_ => ApiProxyHttpClient.Create());

        services.AddCors();
        services
            .AddOptions<Microsoft.AspNetCore.Cors.Infrastructure.CorsOptions>()
            .Configure<IOptions<PortalOptions>>((cors, portal) => cors.AddPolicy(CorsPolicy, policy => policy
                .WithOrigins(portal.Value.Origin)
                // Without this a browser does not send the session cookie along with a call from the portal.
                .AllowCredentials()
                .WithMethods("GET", "POST", "PUT", "DELETE", "PATCH")
                .WithHeaders("Content-Type", "Accept", CrossSiteRequestProtectionMiddleware.RequiredHeader)
                // Headers of the API that the portal reads: where the ticket of a request is, and how long to wait
                // before asking again. And the header that says a 401 means "no session".
                .WithExposedHeaders("Location", "Retry-After", BffAuthenticationDefaults.NoSessionHeader)
                .SetPreflightMaxAge(TimeSpan.FromMinutes(10))));

        return services;
    }

    public static WebApplication UseBff(this WebApplication app)
    {
        var publicBaseUrl = app.Services.GetRequiredService<IOptions<BffOptions>>().Value.PublicBaseUrl;
        if (!string.IsNullOrWhiteSpace(publicBaseUrl))
        {
            // Behind the load balancer every request arrives as http on an internal host. The login builds the
            // callback address it sends to ACM/IDM from the request, so the request is told its public address.
            var publicBaseUri = new Uri(publicBaseUrl);
            // Without the port when it is the usual one: ACM/IDM compares the callback address letter by letter with
            // the one that is registered, and "host:443" is not "host".
            var publicHost = publicBaseUri.IsDefaultPort
                ? new HostString(publicBaseUri.Host)
                : new HostString(publicBaseUri.Host, publicBaseUri.Port);
            app.Use((httpContext, next) =>
            {
                httpContext.Request.Scheme = publicBaseUri.Scheme;
                httpContext.Request.Host = publicHost;
                return next(httpContext);
            });
        }

        app.UseRouting();
        app.UseCors(CorsPolicy);
        app.UseMiddleware<CrossSiteRequestProtectionMiddleware>();
        app.UseAuthentication();

        app.MapGet(BffAuthenticationDefaults.HealthPath, () => Results.Text("healthy"));
        app.MapAuthEndpoints();
        app.MapApiProxy();

        return app;
    }

    private static void AddSessionStore(IServiceCollection services, IConfiguration configuration)
    {
        var dataProtection = services
            .AddDataProtection()
            // The same for every instance, or one cannot read what the other wrote.
            .SetApplicationName("RoadRegistry.BackOffice.Bff");

        var sessionOptions = configuration.GetSection(BffSessionOptions.ConfigurationKey).Get<BffSessionOptions>() ?? new BffSessionOptions();
        if (sessionOptions.Store == SessionStoreType.InMemory)
        {
            services.TryAddSingleton<ISessionStore, InMemorySessionStore>();
            return;
        }

        services.TryAddSingleton<IAmazonDynamoDB>(_ =>
        {
            var config = new AmazonDynamoDBConfig();
            if (!string.IsNullOrWhiteSpace(sessionOptions.DynamoDb.ServiceUrl))
            {
                config.ServiceURL = sessionOptions.DynamoDb.ServiceUrl;
            }
            else
            {
                config.RegionEndpoint = RegionEndpoint.GetBySystemName(sessionOptions.DynamoDb.Region);
            }

            return new AmazonDynamoDBClient(config);
        });
        services.TryAddSingleton<ISessionStore, DynamoDbSessionStore>();

        services
            .AddOptions<KeyManagementOptions>()
            .Configure<IAmazonDynamoDB, IOptions<BffSessionOptions>>((keyManagement, dynamoDb, options) =>
                keyManagement.XmlRepository = new DynamoDbDataProtectionKeyRepository(dynamoDb, options));
        _ = dataProtection;
    }

    private static void AddOptions<TOptions, TValidator>(IServiceCollection services, IConfiguration configuration, string key)
        where TOptions : class
        where TValidator : class, IValidateOptions<TOptions>
    {
        services.AddSingleton<IValidateOptions<TOptions>, TValidator>();
        services
            .AddOptions<TOptions>()
            .Bind(configuration.GetSection(key))
            .ValidateOnStart();
    }
}
