namespace RoadRegistry.BackOffice.Bff;

using System.Threading.Tasks;
using Configuration;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Serilog;

public class Program
{
    public const int HostingPort = 10012;

    protected Program()
    {
    }

    public static async Task Main(string[] args)
    {
        var app = CreateApplication(args);
        try
        {
            await app.RunAsync();
        }
        finally
        {
            await Log.CloseAndFlushAsync();
        }
    }

    /// <param name="configure">Runs before the BFF registers its own services, so what it registers here is what is used.</param>
    public static WebApplication CreateApplication(string[] args, System.Action<WebApplicationBuilder>? configure = null)
    {
        var builder = WebApplication.CreateBuilder(args);
        configure?.Invoke(builder);

        builder.Host.UseSerilog((context, configuration) => configuration
            .ReadFrom.Configuration(context.Configuration)
            .Enrich.FromLogContext());

        builder.WebHost.ConfigureKestrel((_, kestrel) =>
        {
            // No "Server: Kestrel" in every answer.
            kestrel.AddServerHeader = false;
        });
        builder.Services
            .AddOptions<Microsoft.AspNetCore.Server.Kestrel.Core.KestrelServerOptions>()
            .Configure<IOptions<PublicApiOptions>>((kestrel, proxy) =>
                // An extract can be requested with shape files attached, which go through the BFF to the API.
                kestrel.Limits.MaxRequestBodySize = proxy.Value.MaxRequestBodySizeInBytes);

        builder.Services.AddBff(builder.Configuration);

        var app = builder.Build();
        app.UseBff();
        return app;
    }
}
