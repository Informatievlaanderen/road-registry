namespace RoadRegistry.Projector.Infrastructure;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Asp.Versioning.ApiExplorer;
using Autofac;
using Be.Vlaanderen.Basisregisters.Api;
using Be.Vlaanderen.Basisregisters.EventHandling;
using Be.Vlaanderen.Basisregisters.ProjectionHandling.SqlStreamStore;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.OpenApi;
using Newtonsoft.Json;
using NodaTime;
using RoadRegistry.BackOffice;
using RoadRegistry.Editor.Schema;
using RoadRegistry.Extracts.Projections;
using RoadRegistry.Extracts.Schema;
using RoadRegistry.Hosts;
using RoadRegistry.Hosts.Infrastructure.Extensions;
using RoadRegistry.Infrastructure.MartenDb.Projections;
using RoadRegistry.Infrastructure.MartenDb.Setup;
using RoadRegistry.Integration.Schema;
using RoadRegistry.MartenMigration.Projections;
using RoadRegistry.Pbs.Projections;
using RoadRegistry.Pbs.Schema;
using RoadRegistry.IntegrationV1.Projections;
using RoadRegistry.IntegrationV1.Schema;
using RoadRegistry.IntegrationV2.Projections;
using RoadRegistry.IntegrationV2.Schema;
using RoadRegistry.WmsWfsV1Inwinning;
using RoadRegistry.WmsWfsV1Inwinning.Projections;
using RoadRegistry.WmsWfsV2.Projections;
using RoadRegistry.WmsWfsV2.Schema;
using RoadRegistry.Producer.Snapshot.ProjectionHost.GradeSeparatedJunction;
using RoadRegistry.Producer.Snapshot.ProjectionHost.NationalRoad;
using RoadRegistry.Producer.Snapshot.ProjectionHost.RoadNode;
using RoadRegistry.Producer.Snapshot.ProjectionHost.RoadSegment;
using RoadRegistry.Producer.Snapshot.ProjectionHost.RoadSegmentSurface;
using RoadRegistry.Product.Schema;
using RoadRegistry.Projector.EventProcessors;
using RoadRegistry.Projector.Infrastructure.Configuration;
using RoadRegistry.Projector.Infrastructure.Extensions;
using RoadRegistry.Projector.Infrastructure.Modules;
using RoadRegistry.Projector.Infrastructure.Options;
using RoadRegistry.Read.Projections;
using RoadRegistry.StreetName;
using RoadRegistry.Sync.OrganizationRegistry;
using RoadRegistry.Sync.StreetNameRegistry;
using RoadRegistry.Wfs.Schema;
using RoadRegistry.Wms.Schema;

public class Startup
{
    private readonly IConfiguration _configuration;

    public Startup(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    // Catch-up tuning lives in the same configuration section as the projection's BatchSize. Absent keys fall back to
    // the defaults on ProjectionCatchUpOptions, so an environment only has to name what it wants to change.
    private ProjectionCatchUpOptions GetCatchUpOptions(string projectionName)
    {
        return _configuration.GetSection(projectionName).Get<ProjectionCatchUpOptions>() ?? ProjectionCatchUpOptions.Default;
    }

    // The options the live read model is registered with, built again for a context this host news up itself - which
    // is how a second schema is served from the same context type, since AddDbContextFactory is keyed by that type.
    private static DbContextOptions<TContext> BuildSqlServerOptions<TContext>(IServiceProvider sp, string connectionName, string schema)
        where TContext : DbContext
    {
        var connectionString = sp.GetRequiredService<IConfiguration>().GetRequiredConnectionString(connectionName);

        return new DbContextOptionsBuilder<TContext>()
            .UseSqlServer(connectionString, o => o
                .EnableRetryOnFailure()
                .UseNetTopologySuite())
            .UseSchema(schema)
            .Options;
    }

    public void ConfigureServices(IServiceCollection services)
    {
        var baseUrl = _configuration.GetValue<string>("BaseUrl")?.TrimEnd('/') ?? string.Empty;
        var projectionOptions = _configuration.GetOptions<ProjectionOptions>("Projections");

        services
            .ConfigureDefaultForApi<Startup>(new StartupConfigureOptions
            {
                Cors =
                {
                    Origins = _configuration
                        .GetSection("Cors")
                        .GetChildren()
                        .Select(c => c.Value!)
                        .ToArray()
                },
                Server =
                {
                    BaseUrl = baseUrl
                },
                Swagger =
                {
                    ApiInfo = (provider, description) => new OpenApiInfo
                    {
                        Version = description.ApiVersion.ToString(),
                        Title = "Basisregisters Vlaanderen Road Registry API",
                        Description = GetApiLeadingText(description),
                        Contact = new OpenApiContact
                        {
                            Name = "Digitaal Vlaanderen",
                            Email = "digitaal.vlaanderen@vlaanderen.be",
                            Url = new Uri("https://legacy.basisregisters.vlaanderen")
                        }
                    },
                    XmlCommentPaths = [typeof(Startup).GetTypeInfo().Assembly.GetName().Name ?? "RoadRegistry.Projector"]
                }
            })
            .AddValidatorsFromAssemblyContaining<Startup>()
            .RegisterLoggingModule()
            .AddSingleton(projectionOptions)

            .AddDbContext<EditorContext>(WellKnownConnectionNames.EditorProjections)
            .AddDbContext<ProductContext>(WellKnownConnectionNames.ProductProjections)
            .AddDbContext<WfsContext>(WellKnownConnectionNames.WfsProjections)
            .AddDbContext<WmsContext>(WellKnownConnectionNames.WmsProjections)
            .AddDbContext<RoadNodeProducerSnapshotContext>(WellKnownConnectionNames.ProducerSnapshotProjections)
            .AddDbContext<RoadSegmentProducerSnapshotContext>(WellKnownConnectionNames.ProducerSnapshotProjections)
            .AddDbContext<NationalRoadProducerSnapshotContext>(WellKnownConnectionNames.ProducerSnapshotProjections)
            .AddDbContext<GradeSeparatedJunctionProducerSnapshotContext>(WellKnownConnectionNames.ProducerSnapshotProjections)
            .AddDbContext<RoadSegmentSurfaceProducerSnapshotContext>(WellKnownConnectionNames.ProducerSnapshotProjections)
            .AddDbContext<BackOfficeProcessorDbContext>(WellKnownConnectionNames.Events)
            .AddDbContext<OrganizationConsumerContext>(WellKnownConnectionNames.OrganizationConsumerProjections)
            .AddDbContext<StreetNameSnapshotConsumerContext>(WellKnownConnectionNames.StreetNameSnapshotConsumer)
            .AddDbContext<StreetNameSnapshotProjectionContext>(WellKnownConnectionNames.StreetNameProjections)
            .AddDbContext<StreetNameEventConsumerContext>(WellKnownConnectionNames.StreetNameEventConsumer)
            .AddDbContext<StreetNameEventProjectionContext>(WellKnownConnectionNames.StreetNameProjections)
            .AddDbContext<IntegrationContext>(WellKnownConnectionNames.IntegrationProjections)
            .AddDbContext<MartenMigrationContext>(WellKnownConnectionNames.MartenMigration)

            .AddHttpClient()
            .AddStreetNameClient()
            .AddMartenRoad((options, sp) =>
            {
                // Registered whatever is enabled: the desired state of a projection has to outlive the projection
                // being switched off, and the daemon and the supervisor read it for every known shard.
                options.ConfigureMartenProjectionState();

                if (projectionOptions.Extract.Enabled)
                {
                    var batchSize = _configuration.GetRequiredValue<int>($"{nameof(RoadNetworkChangesExtractProjection)}:BatchSize");
                    options.AddRoadNetworkChangesProjection(new RoadNetworkChangesExtractProjection(batchSize, sp.GetRequiredService<ILoggerFactory>()));
                }

                if (projectionOptions.Read.Enabled)
                {
                    var batchSize = _configuration.GetRequiredValue<int>($"{nameof(RoadNetworkChangesReadProjection)}:BatchSize");
                    options.AddRoadNetworkChangesProjection(new RoadNetworkChangesReadProjection(batchSize, sp.GetRequiredService<ILoggerFactory>(), sp.GetRequiredService<IStreetNameClient>()));
                }

                if (projectionOptions.Pbs.Enabled)
                {
                    var batchSize = _configuration.GetRequiredValue<int>($"{nameof(RoadNetworkChangesPbsProjection)}:BatchSize");
                    options.AddRoadNetworkChangesProjection(new RoadNetworkChangesPbsProjection(batchSize, sp.GetRequiredService<ILoggerFactory>(), sp.GetRequiredService<IDbContextFactory<PbsContext>>(), GetCatchUpOptions(nameof(RoadNetworkChangesPbsProjection))));

                    // The same projection filling the shadow schema, on the settings of the one it shadows: it is a
                    // rebuild of that read model, so it is only interesting while it is behind the one it will replace.
                    if (projectionOptions.Pbs.Shadow.Enabled)
                    {
                        options.AddRoadNetworkChangesProjection(new RoadNetworkChangesPbsTempProjection(batchSize, sp.GetRequiredService<ILoggerFactory>(), sp.GetRequiredService<TempSchemaDbContextFactory<PbsContext>>(), GetCatchUpOptions(nameof(RoadNetworkChangesPbsProjection))));
                    }
                }

                if (projectionOptions.WmsWfsV2.Enabled)
                {
                    var batchSize = _configuration.GetRequiredValue<int>($"{nameof(RoadNetworkChangesWmsWfsV2Projection)}:BatchSize");
                    options.AddRoadNetworkChangesProjection(new RoadNetworkChangesWmsWfsV2Projection(batchSize, sp.GetRequiredService<ILoggerFactory>(), sp.GetRequiredService<IDbContextFactory<WmsWfsV2Context>>(), GetCatchUpOptions(nameof(RoadNetworkChangesWmsWfsV2Projection))));

                    if (projectionOptions.WmsWfsV2.Shadow.Enabled)
                    {
                        options.AddRoadNetworkChangesProjection(new RoadNetworkChangesWmsWfsV2TempProjection(batchSize, sp.GetRequiredService<ILoggerFactory>(), sp.GetRequiredService<TempSchemaDbContextFactory<WmsWfsV2Context>>(), GetCatchUpOptions(nameof(RoadNetworkChangesWmsWfsV2Projection))));
                    }

                    // What the V1 WMS/WFS leave out because it is ingewonnen; goes with the V1 data.
                    options.AddRoadNetworkChangesProjection(new RoadNetworkChangesWmsWfsV1InwinningProjection(batchSize, sp.GetRequiredService<ILoggerFactory>(), sp.GetRequiredService<IDbContextFactory<WmsWfsV1InwinningContext>>(), GetCatchUpOptions(nameof(RoadNetworkChangesWmsWfsV1InwinningProjection))));
                }

                if (projectionOptions.IntegrationV1.Enabled)
                {
                    var batchSize = _configuration.GetRequiredValue<int>($"{nameof(RoadNetworkChangesIntegrationV1Projection)}:BatchSize");
                    options.AddRoadNetworkChangesProjection(new RoadNetworkChangesIntegrationV1Projection(batchSize, sp.GetRequiredService<ILoggerFactory>(), sp.GetRequiredService<IDbContextFactory<IntegrationV1Context>>(), GetCatchUpOptions(nameof(RoadNetworkChangesIntegrationV1Projection))));

                    if (projectionOptions.IntegrationV1.Shadow.Enabled)
                    {
                        options.AddRoadNetworkChangesProjection(new RoadNetworkChangesIntegrationV1TempProjection(batchSize, sp.GetRequiredService<ILoggerFactory>(), sp.GetRequiredService<TempSchemaDbContextFactory<IntegrationV1Context>>(), GetCatchUpOptions(nameof(RoadNetworkChangesIntegrationV1Projection))));
                    }
                }

                if (projectionOptions.IntegrationV2.Enabled)
                {
                    var batchSize = _configuration.GetRequiredValue<int>($"{nameof(RoadNetworkChangesIntegrationV2Projection)}:BatchSize");
                    options.AddRoadNetworkChangesProjection(new RoadNetworkChangesIntegrationV2Projection(batchSize, sp.GetRequiredService<ILoggerFactory>(), sp.GetRequiredService<IDbContextFactory<IntegrationV2Context>>(), GetCatchUpOptions(nameof(RoadNetworkChangesIntegrationV2Projection))));

                    if (projectionOptions.IntegrationV2.Shadow.Enabled)
                    {
                        options.AddRoadNetworkChangesProjection(new RoadNetworkChangesIntegrationV2TempProjection(batchSize, sp.GetRequiredService<ILoggerFactory>(), sp.GetRequiredService<TempSchemaDbContextFactory<IntegrationV2Context>>(), GetCatchUpOptions(nameof(RoadNetworkChangesIntegrationV2Projection))));
                    }
                }
            }).Services
            .AddMartenDatabaseMigrator()
            .AddSingleton<MartenProjectionDaemonAccessor>()
            .AddSingleton<MartenProjectionStateStore>()
            .AddSingleton<MartenShardStopper>()
            .AddHostedService<MartenProjectionsDaemonHostedService>()
            // Keeps every Marten projection resilient: if a shard pauses on an error it is periodically resumed, while
            // all other projections keep running and the host is never affected.
            .AddHostedService<MartenProjectionSupervisor>()
            ;

        if (projectionOptions.Pbs.Enabled)
        {
            services
                .AddDbContextFactory<PbsContext>((sp, options) =>
                {
                    var connectionString = sp.GetRequiredService<IConfiguration>().GetRequiredConnectionString(WellKnownConnectionNames.PbsProjections);
                    options.UseSqlServer(connectionString, o => o
                        .EnableRetryOnFailure()
                        .UseNetTopologySuite());
                })
                .AddSingleton<IDbMigratorFactory, PbsContextMigratorFactory>()
                // One-time sync of the PBS enum-based code lists (Wegbeheerder code list is event-driven instead).
                .AddHostedService<PbsCodeListSyncService>()
                // Whatever the shadow switches say: the projections page truncates the shadow through it, and the
                // promotion rebuilds its indexes through it.
                .AddSingleton(sp => new TempSchemaDbContextFactory<PbsContext>(
                    () => new PbsContext(BuildSqlServerOptions<PbsContext>(sp, WellKnownConnectionNames.PbsProjections, WellKnownSchemas.PbsTempSchema))));

            if (projectionOptions.Pbs.Shadow.Enabled)
            {
                // The enum code lists carry no events, so a replay cannot restore them: the shadow schema needs the
                // same sync as the live one, or it would be promoted with empty code lists.
                services.AddHostedService(sp => new PbsCodeListSyncService(
                    sp.GetRequiredService<TempSchemaDbContextFactory<PbsContext>>(),
                    sp.GetRequiredService<ILogger<PbsCodeListSyncService>>()));
            }
        }

        if (projectionOptions.WmsWfsV2.Enabled)
        {
            services
                .AddDbContextFactory<WmsWfsV2Context>((sp, options) =>
                {
                    var connectionString = sp.GetRequiredService<IConfiguration>().GetRequiredConnectionString(WellKnownConnectionNames.WmsWfsV2Projections);
                    options.UseSqlServer(connectionString, o => o
                        .EnableRetryOnFailure()
                        .UseNetTopologySuite());
                })
                .AddSingleton<IDbMigratorFactory, WmsWfsV2ContextMigratorFactory>()
                // The same database, which the V1 WMS/WFS read models share.
                .AddDbContextFactory<WmsWfsV1InwinningContext>((sp, options) =>
                {
                    var connectionString = sp.GetRequiredService<IConfiguration>().GetRequiredConnectionString(WellKnownConnectionNames.WmsWfsV2Projections);
                    options.UseSqlServer(connectionString, o => o.EnableRetryOnFailure());
                })
                .AddSingleton<IDbMigratorFactory, WmsWfsV1InwinningContextMigratorFactory>()
                .AddSingleton(sp => new TempSchemaDbContextFactory<WmsWfsV2Context>(
                    () => new WmsWfsV2Context(BuildSqlServerOptions<WmsWfsV2Context>(sp, WellKnownConnectionNames.WmsWfsV2Projections, WellKnownSchemas.WmsWfsV2TempSchema))));
        }

        if (projectionOptions.IntegrationV1.Enabled)
        {
            services
                .AddDbContextFactory<IntegrationV1Context>(ConfigureIntegrationDatabase)
                .AddSingleton<IDbMigratorFactory, IntegrationV1ContextMigratorFactory>()
                .AddSingleton(sp => new TempSchemaDbContextFactory<IntegrationV1Context>(
                    () => new IntegrationV1Context(BuildIntegrationOptions<IntegrationV1Context>(sp, WellKnownSchemas.IntegrationV1TempSchema))));
        }

        if (projectionOptions.IntegrationV2.Enabled)
        {
            services
                .AddDbContextFactory<IntegrationV2Context>(ConfigureIntegrationDatabase)
                .AddSingleton<IDbMigratorFactory, IntegrationV2ContextMigratorFactory>()
                .AddSingleton(sp => new TempSchemaDbContextFactory<IntegrationV2Context>(
                    () => new IntegrationV2Context(BuildIntegrationOptions<IntegrationV2Context>(sp, WellKnownSchemas.IntegrationV2TempSchema))));
        }

        // extracts projections until GRB has been migrated
        {
	        services
	            .AddSingleton<IClock>(SystemClock.Instance)
	            .AddSingleton<Scheduler>()
	            .AddSingleton(new EnvelopeFactory(
	                ExtractsEventProcessor.EventMapping,
	                new EventDeserializer((eventData, eventType) =>
	                    JsonConvert.DeserializeObject(eventData, eventType, ExtractsEventProcessor.SerializerSettings)))
	            )
	            .AddExtractsDbContextFactory(QueryTrackingBehavior.TrackAll, WellKnownConnectionNames.ExtractsAdmin)
                .AddSingleton<IDbMigratorFactory, ExtractsDbContextMigratorFactory>()
	            .AddDbContextEventProcessorServices<ExtractsEventProcessor, ExtractsDbContext>(_ =>
	            [
	                new ExtractRequestProjection(),
	                new ExtractDownloadProjection(),
	            ])
	            .AddHostedService<ExtractsEventProcessor>();
        }

        AddShadowReadModels(services, projectionOptions);
    }

    private static void ConfigureIntegrationDatabase(IServiceProvider sp, DbContextOptionsBuilder options)
    {
        var connectionString = sp.GetRequiredService<IConfiguration>().GetRequiredConnectionString(WellKnownConnectionNames.IntegrationProjections);
        options.UseNpgsql(connectionString, o => o
            .EnableRetryOnFailure()
            .UseNetTopologySuite());
    }

    private static DbContextOptions<TContext> BuildIntegrationOptions<TContext>(IServiceProvider sp, string schema)
        where TContext : DbContext
    {
        var options = new DbContextOptionsBuilder<TContext>();
        ConfigureIntegrationDatabase(sp, options);

        return options.UseSchema(schema).Options;
    }

    // The shadow read models: created before the daemon starts when their projection runs, and promoted through
    // POST projections/{id}/promote. Registered last, because Program runs the migrators in registration order: finishing
    // an interrupted promotion has to come after the migrations of the schema it promotes into.
    private static void AddShadowReadModels(IServiceCollection services, ProjectionOptions projectionOptions)
    {
        var bootstrapped = new List<(string Schema, Func<IServiceProvider, DbContext> CreateDbContext)>();

        if (projectionOptions.Pbs.Enabled)
        {
            Func<IServiceProvider, DbContext> createShadowContext = sp => sp.GetRequiredService<TempSchemaDbContextFactory<PbsContext>>().CreateDbContext();
            if (projectionOptions.Pbs.Shadow.Enabled)
            {
                bootstrapped.Add((WellKnownSchemas.PbsTempSchema, createShadowContext));
            }

            AddShadowReadModelPromoter(services,
                new ShadowReadModel(
                    "PBS",
                    WellKnownConnectionNames.PbsProjections,
                    WellKnownSchemas.PbsSchema,
                    WellKnownSchemas.PbsTempSchema,
                    nameof(RoadNetworkChangesPbsProjection),
                    nameof(RoadNetworkChangesPbsTempProjection),
                    MigrationTables.Pbs),
                projectionOptions.Pbs.Shadow.Enabled,
                createShadowContext);
        }

        if (projectionOptions.WmsWfsV2.Enabled)
        {
            Func<IServiceProvider, DbContext> createShadowContext = sp => sp.GetRequiredService<TempSchemaDbContextFactory<WmsWfsV2Context>>().CreateDbContext();
            if (projectionOptions.WmsWfsV2.Shadow.Enabled)
            {
                bootstrapped.Add((WellKnownSchemas.WmsWfsV2TempSchema, createShadowContext));
            }

            AddShadowReadModelPromoter(services,
                new ShadowReadModel(
                    "WmsWfsV2",
                    WellKnownConnectionNames.WmsWfsV2Projections,
                    WellKnownSchemas.WmsWfsV2Schema,
                    WellKnownSchemas.WmsWfsV2TempSchema,
                    nameof(RoadNetworkChangesWmsWfsV2Projection),
                    nameof(RoadNetworkChangesWmsWfsV2TempProjection),
                    MigrationTables.WmsWfsV2),
                projectionOptions.WmsWfsV2.Shadow.Enabled,
                createShadowContext);
        }

        if (projectionOptions.IntegrationV1.Enabled)
        {
            if (projectionOptions.IntegrationV1.Shadow.Enabled)
            {
                bootstrapped.Add((WellKnownSchemas.IntegrationV1TempSchema, sp => sp.GetRequiredService<TempSchemaDbContextFactory<IntegrationV1Context>>().CreateDbContext()));
            }

            AddPostgreSqlShadowReadModelPromoter(services,
                new ShadowReadModel(
                    "IntegrationV1",
                    WellKnownConnectionNames.IntegrationProjections,
                    WellKnownSchemas.IntegrationV1Schema,
                    WellKnownSchemas.IntegrationV1TempSchema,
                    nameof(RoadNetworkChangesIntegrationV1Projection),
                    nameof(RoadNetworkChangesIntegrationV1TempProjection),
                    MigrationTables.Integration),
                projectionOptions.IntegrationV1.Shadow.Enabled);
        }

        if (projectionOptions.IntegrationV2.Enabled)
        {
            if (projectionOptions.IntegrationV2.Shadow.Enabled)
            {
                bootstrapped.Add((WellKnownSchemas.IntegrationV2TempSchema, sp => sp.GetRequiredService<TempSchemaDbContextFactory<IntegrationV2Context>>().CreateDbContext()));
            }

            AddPostgreSqlShadowReadModelPromoter(services,
                new ShadowReadModel(
                    "IntegrationV2",
                    WellKnownConnectionNames.IntegrationProjections,
                    WellKnownSchemas.IntegrationV2Schema,
                    WellKnownSchemas.IntegrationV2TempSchema,
                    nameof(RoadNetworkChangesIntegrationV2Projection),
                    nameof(RoadNetworkChangesIntegrationV2TempProjection),
                    MigrationTables.Integration),
                projectionOptions.IntegrationV2.Shadow.Enabled);
        }

        // Before the daemon: the shadow projections write through a model whose tables the migrations do not create.
        if (bootstrapped.Count > 0)
        {
            services.AddSingleton<IDbMigratorFactory>(sp => new TempSchemaBootstrapperFactory(
                bootstrapped.Select(x => (x.Schema, (Func<DbContext>)(() => x.CreateDbContext(sp)))).ToList()));
        }
    }

    // One promoter per read model, for the projections controller, and the migrator that finishes a promotion the host
    // was stopped in the middle of. Whatever the shadow switch says: the promotion is asked for once it is off.
    private static void AddShadowReadModelPromoter(
        IServiceCollection services,
        ShadowReadModel readModel,
        bool shadowEnabled,
        Func<IServiceProvider, DbContext> createShadowContext)
    {
        IShadowReadModelPromoter CreatePromoter(IServiceProvider sp)
        {
            var configuration = sp.GetRequiredService<IConfiguration>();
            return new ShadowReadModelPromoter(
                readModel,
                shadowEnabled,
                configuration.GetRequiredConnectionString(readModel.SqlConnectionName),
                configuration.GetRequiredConnectionString(WellKnownConnectionNames.Marten),
                () => createShadowContext(sp),
                sp.GetRequiredService<ILogger<ShadowReadModelPromoter>>());
        }

        AddShadowReadModelPromoter(services, readModel, CreatePromoter);
    }

    private static void AddPostgreSqlShadowReadModelPromoter(IServiceCollection services, ShadowReadModel readModel, bool shadowEnabled)
    {
        AddShadowReadModelPromoter(services, readModel, sp =>
        {
            var configuration = sp.GetRequiredService<IConfiguration>();
            return new PostgreSqlShadowReadModelPromoter(
                readModel,
                shadowEnabled,
                configuration.GetRequiredConnectionString(readModel.SqlConnectionName),
                configuration.GetRequiredConnectionString(WellKnownConnectionNames.Marten),
                sp.GetRequiredService<ILogger<PostgreSqlShadowReadModelPromoter>>());
        });
    }

    private static void AddShadowReadModelPromoter(IServiceCollection services, ShadowReadModel readModel, Func<IServiceProvider, IShadowReadModelPromoter> createPromoter)
    {
        // The recovery uses the very promoter the controller gets, not a second one built the same way.
        services
            .AddSingleton(createPromoter)
            .AddSingleton<IDbMigratorFactory>(sp => new ShadowReadModelPromotionRecoveryFactory(
                sp.GetServices<IShadowReadModelPromoter>().Single(promoter => promoter.ReadModel == readModel)));
    }

    public void Configure(
        IServiceProvider serviceProvider,
        IApplicationBuilder app,
        IWebHostEnvironment env,
        IHostApplicationLifetime appLifetime,
        ILoggerFactory loggerFactory,
        IApiVersionDescriptionProvider apiVersionProvider)
    {
        app
            .UseDefaultForApi(new StartupUseOptions
            {
                Common =
                {
                    ApplicationContainer = new ContainerBuilder().Build(),
                    ServiceProvider = serviceProvider,
                    HostingEnvironment = env,
                    ApplicationLifetime = appLifetime,
                    LoggerFactory = loggerFactory
                },
                Api =
                {
                    VersionProvider = apiVersionProvider,
                    Info = groupName =>
                        $"Basisregisters.Vlaanderen - Road Registry API {groupName}",
                    CSharpClientOptions =
                    {
                        ClassName = "RoadRegistryProjector",
                        Namespace = "Be.Vlaanderen.Basisregisters"
                    },
                    TypeScriptClientOptions =
                    {
                        ClassName = "RoadRegistryProjector"
                    }
                },
                Server =
                {
                    PoweredByName = "Vlaamse overheid - Basisregisters Vlaanderen",
                    ServerName = "Digitaal Vlaanderen"
                },
                MiddlewareHooks =
                {
                    AfterMiddleware = x => x.UseMiddleware<AddNoCacheHeadersMiddleware>()
                }
            });
    }

    private static string GetApiLeadingText(ApiVersionDescription description)
    {
        return $"Momenteel leest u de documentatie voor versie {description.ApiVersion} van de Basisregisters Vlaanderen Road Registry API{string.Format(description.IsDeprecated ? ", **deze API versie is niet meer ondersteund * *." : ".")}";
    }
}
