namespace RoadRegistry.Projector.Infrastructure.Modules;

using Autofac;
using Autofac.Extensions.DependencyInjection;
using BackOffice;
using Be.Vlaanderen.Basisregisters.Api.Exceptions;
using Editor.Schema;
using Hosts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Options;
using Product.Schema;
using RoadRegistry.Hosts.Infrastructure.Extensions;
using Sync.StreetNameRegistry;
using System;
using System.Collections.Generic;
using Integration.Schema;
using MartenMigration.Projections;
using Wfs.Schema;
using Wms.Schema;

public class ApiModule : Module
{
    private readonly IConfiguration _configuration;
    private readonly Dictionary<ProjectionDetail, Func<DbContext>> _listOfProjections = new();
    private readonly List<ProjectionDetail> _martenProjections = new();
    private readonly IServiceCollection _services;

    public ApiModule(
        IConfiguration configuration,
        IServiceCollection services)
    {
        _configuration = configuration;
        _services = services;
    }

    protected override void Load(ContainerBuilder builder)
    {
        builder
            .RegisterType<ProblemDetailsHelper>()
            .AsSelf();
        _services.AddStreamStore();
        RegisterProjections();
        _services.AddSingleton(_listOfProjections);
        _services.AddSingleton<IReadOnlyList<ProjectionDetail>>(_martenProjections);
        builder.Populate(_services);
    }

    private void RegisterProjections()
    {
        var projectionOptions = _configuration.GetOptions<ProjectionOptions>("Projections");

        if (projectionOptions.ProducerSnapshot.Enabled)
        {
            RegisterProducerSnapshotProjection();
        }

        if (projectionOptions.Product.Enabled)
        {
            RegisterProductProjection();
        }

        if (projectionOptions.Editor.Enabled)
        {
            RegisterEditorProjections();
        }

        if (projectionOptions.Wms.Enabled)
        {
            RegisterWmsProjections();
        }

        if (projectionOptions.Wfs.Enabled)
        {
            RegisterWfsProjections();
        }

        if (projectionOptions.BackOfficeProcessors.Enabled)
        {
            RegisterBackOfficeProcessors();
        }

        if (projectionOptions.Integration.Enabled)
        {
            RegisterIntegrationProjections();
        }

        if (projectionOptions.StreetNameSync.Enabled)
        {
            RegisterStreetNameProjection();
        }

        if (projectionOptions.MartenMigration.Enabled)
        {
            RegisterMartenMigrationProjection();
        }

        if (projectionOptions.Extract.Enabled)
        {
            RegisterExtractMartenProjection();
        }

        if (projectionOptions.Read.Enabled)
        {
            RegisterReadMartenProjection();
        }

        if (projectionOptions.Pbs.Enabled)
        {
            RegisterPbsMartenProjection();

            if (projectionOptions.Pbs.Shadow.Enabled)
            {
                RegisterPbsShadowMartenProjection();
            }
        }

        if (projectionOptions.WmsWfsV2.Enabled)
        {
            RegisterWmsWfsV2MartenProjection();

            if (projectionOptions.WmsWfsV2.Shadow.Enabled)
            {
                RegisterWmsWfsV2ShadowMartenProjection();
            }
        }

        if (projectionOptions.IntegrationV1.Enabled)
        {
            RegisterIntegrationV1MartenProjection();

            if (projectionOptions.IntegrationV1.Shadow.Enabled)
            {
                RegisterIntegrationV1ShadowMartenProjection();
            }
        }

        if (projectionOptions.IntegrationV2.Enabled)
        {
            RegisterIntegrationV2MartenProjection();

            if (projectionOptions.IntegrationV2.Shadow.Enabled)
            {
                RegisterIntegrationV2ShadowMartenProjection();
            }
        }
    }

    private void RegisterProducerSnapshotProjection()
    {
        RegisterProjection<Producer.Snapshot.ProjectionHost.RoadNode.RoadNodeProducerSnapshotContext>(new ProjectionDetail
        {
            Id = "roadregistry-producer-roadnode-snapshot-projectionhost",
            Description = "",
            Name = "Producer Snapshot - RoadNode",
            WellKnownConnectionName = WellKnownConnectionNames.ProducerSnapshotProjections,
            FallbackDesiredState = "subscribed"
        });

        RegisterProjection<Producer.Snapshot.ProjectionHost.RoadSegment.RoadSegmentProducerSnapshotContext>(new ProjectionDetail
        {
            Id = "roadregistry-producer-roadsegment-snapshot-projectionhost",
            Description = "",
            Name = "Producer Snapshot - RoadSegment",
            WellKnownConnectionName = WellKnownConnectionNames.ProducerSnapshotProjections,
            FallbackDesiredState = "subscribed"
        });

        RegisterProjection<Producer.Snapshot.ProjectionHost.RoadSegmentSurface.RoadSegmentSurfaceProducerSnapshotContext>(new ProjectionDetail
        {
            Id = "roadregistry-producer-roadsegmentsurface-snapshot-projectionhost",
            Description = "",
            Name = "Producer Snapshot - RoadSegmentSurface",
            WellKnownConnectionName = WellKnownConnectionNames.ProducerSnapshotProjections,
            FallbackDesiredState = "subscribed"
        });

        RegisterProjection<Producer.Snapshot.ProjectionHost.GradeSeparatedJunction.GradeSeparatedJunctionProducerSnapshotContext>(new ProjectionDetail
        {
            Id = "roadregistry-producer-gradeseparatedjunction-snapshot-projectionhost",
            Description = "",
            Name = "Producer Snapshot - GradeSeparatedJunction",
            WellKnownConnectionName = WellKnownConnectionNames.ProducerSnapshotProjections,
            FallbackDesiredState = "subscribed"
        });

        RegisterProjection<Producer.Snapshot.ProjectionHost.NationalRoad.NationalRoadProducerSnapshotContext>(new ProjectionDetail
        {
            Id = "roadregistry-producer-nationalroad-snapshot-projectionhost",
            Description = "",
            Name = "Producer Snapshot - NationalRoad",
            WellKnownConnectionName = WellKnownConnectionNames.ProducerSnapshotProjections,
            FallbackDesiredState = "subscribed"
        });
    }

    private void RegisterProductProjection()
    {
        RegisterProjection<ProductContext>(new ProjectionDetail
        {
            Id = "roadregistry-product-projectionhost",
            Description = "",
            Name = "Product - RoadNetwork",
            WellKnownConnectionName = WellKnownConnectionNames.ProductProjections,
            FallbackDesiredState = "subscribed"
        });

        RegisterProjection<ProductContext>(new ProjectionDetail
        {
            Id = "roadregistry-product-organization-v2-projectionhost",
            Description = "",
            Name = "Product - Organization",
            WellKnownConnectionName = WellKnownConnectionNames.ProductProjections,
            FallbackDesiredState = "subscribed"
        });
    }

    private void RegisterEditorProjections()
    {
        RegisterProjection<EditorContext>(new ProjectionDetail
        {
            Id = "roadregistry-editor-projectionhost",
            Description = "",
            Name = "Editor - RoadNetwork",
            WellKnownConnectionName = WellKnownConnectionNames.EditorProjections,
            FallbackDesiredState = "subscribed"
        });

        RegisterProjection<EditorContext>(new ProjectionDetail
        {
            Id = "roadregistry-editor-changefeed-projectionhost",
            Description = "",
            Name = "Editor - Change Feed",
            WellKnownConnectionName = WellKnownConnectionNames.EditorProjections,
            FallbackDesiredState = "subscribed"
        });

        RegisterProjection<EditorContext>(new ProjectionDetail
        {
            Id = "roadregistry-editor-extractdownload-projectionhost",
            Description = "",
            Name = "Editor - Extract Download",
            WellKnownConnectionName = WellKnownConnectionNames.EditorProjections,
            FallbackDesiredState = "subscribed"
        });

        RegisterProjection<EditorContext>(new ProjectionDetail
        {
            Id = "roadregistry-editor-extractrequest-projectionhost",
            Description = "",
            Name = "Editor - Extract Request",
            WellKnownConnectionName = WellKnownConnectionNames.EditorProjections,
            FallbackDesiredState = "subscribed"
        });

        RegisterProjection<EditorContext>(new ProjectionDetail
        {
            Id = "roadregistry-editor-extractupload-projectionhost",
            Description = "",
            Name = "Editor - Extract Upload",
            WellKnownConnectionName = WellKnownConnectionNames.EditorProjections,
            FallbackDesiredState = "subscribed"
        });

        RegisterProjection<EditorContext>(new ProjectionDetail
        {
            Id = "roadregistry-editor-organization-v2-projectionhost",
            Description = "",
            Name = "Editor - Organization",
            WellKnownConnectionName = WellKnownConnectionNames.EditorProjections,
            FallbackDesiredState = "subscribed"
        });

        RegisterProjection<EditorContext>(new ProjectionDetail
        {
            Id = "roadregistry-editor-roadsegmentversion-projectionhost",
            Description = "",
            Name = "Editor - RoadSegment Version",
            WellKnownConnectionName = WellKnownConnectionNames.EditorProjections,
            FallbackDesiredState = "subscribed"
        });
    }

    private void RegisterWmsProjections()
    {
        RegisterProjection<WmsContext>(new ProjectionDetail
        {
            Id = "roadregistry-wms-projectionhost",
            Description = "Projectie die de wegen data voor het WMS wegenregister voorziet.",
            Name = "WMS Wegen",
            WellKnownConnectionName = WellKnownConnectionNames.WmsProjections,
            FallbackDesiredState = "subscribed"
        });
    }

    private void RegisterWfsProjections()
    {
        RegisterProjection<WfsContext>(new ProjectionDetail
        {
            Id = "roadregistry-wfs-projectionhost",
            Description = "Projectie die de wegen data voor het WFS wegenregister voorziet.",
            Name = "WFS Wegen",
            WellKnownConnectionName = WellKnownConnectionNames.WfsProjections,
            FallbackDesiredState = "subscribed"
        });
    }

    private void RegisterBackOfficeProcessors()
    {
        RegisterProjection<BackOfficeProcessorDbContext>(new ProjectionDetail
        {
            Id = WellKnownQueues.EventQueue,
            Description = "Verwerker van events",
            Name = "BackOffice Processor - Event",
            WellKnownConnectionName = WellKnownConnectionNames.Events,
            FallbackDesiredState = "subscribed"
        });

        RegisterProjection<BackOfficeProcessorDbContext>(new ProjectionDetail
        {
            Id = WellKnownQueues.CommandQueue,
            Description = "Verwerker van commando's",
            Name = "BackOffice Processor - Command",
            WellKnownConnectionName = WellKnownConnectionNames.Events,
            FallbackDesiredState = "subscribed"
        });
    }

    private void RegisterIntegrationProjections()
    {
        RegisterProjection<IntegrationContext>(new ProjectionDetail
        {
            Id = "roadregistry-integration-organization-latestitem-projectionhost",
            Description = "",
            Name = "Integration - Organization Latest Item",
            WellKnownConnectionName = WellKnownConnectionNames.IntegrationProjections,
            FallbackDesiredState = "subscribed"
        });

        RegisterProjection<IntegrationContext>(new ProjectionDetail
        {
            Id = "roadregistry-integration-organization-version-projectionhost",
            Description = "",
            Name = "Integration - Organization Version",
            WellKnownConnectionName = WellKnownConnectionNames.IntegrationProjections,
            FallbackDesiredState = "subscribed"
        });

        RegisterProjection<IntegrationContext>(new ProjectionDetail
        {
            Id = "roadregistry-integration-roadnetwork-latestitem-projectionhost",
            Description = "",
            Name = "Integration - RoadNetwork Latest Item",
            WellKnownConnectionName = WellKnownConnectionNames.IntegrationProjections,
            FallbackDesiredState = "subscribed"
        });

        RegisterProjection<IntegrationContext>(new ProjectionDetail
        {
            Id = "roadregistry-integration-roadnetwork-version-projectionhost",
            Description = "",
            Name = "Integration - RoadNetwork Version",
            WellKnownConnectionName = WellKnownConnectionNames.IntegrationProjections,
            FallbackDesiredState = "subscribed"
        });
    }

    private void RegisterStreetNameProjection()
    {
        RegisterProjection<StreetNameSnapshotProjectionContext>(new ProjectionDetail
        {
            Id = "roadregistry-sync-streetnameprojection",
            Description = "",
            Name = "Sync - Street Name Snapshot",
            WellKnownConnectionName = WellKnownConnectionNames.StreetNameProjections,
            FallbackDesiredState = "subscribed"
        });
        RegisterProjection<StreetNameEventProjectionContext>(new ProjectionDetail
        {
            Id = "roadregistry-sync-streetnameeventprojection",
            Description = "",
            Name = "Sync - Street Name Event",
            WellKnownConnectionName = WellKnownConnectionNames.StreetNameProjections,
            FallbackDesiredState = "subscribed"
        });
    }

    private void RegisterMartenMigrationProjection()
    {
        RegisterProjection<MartenMigrationContext>(new ProjectionDetail
        {
            Id = "roadregistry-martenmigration",
            Description = "",
            Name = "V1 to V2 Marten Migration",
            WellKnownConnectionName = WellKnownConnectionNames.MartenMigration,
            FallbackDesiredState = "subscribed"
        });
    }

    private void RegisterExtractMartenProjection()
    {
        _martenProjections.Add(new ProjectionDetail
        {
            Id = WellKnownProjectionStateNames.RoadNetworkChangesExtractProjection,
            Name = "V2 - Extracts",
            Description = string.Empty,
            FallbackDesiredState = "subscribed"
        });
    }

    private void RegisterReadMartenProjection()
    {
        _martenProjections.Add(new ProjectionDetail
        {
            Id = WellKnownProjectionStateNames.RoadNetworkChangesReadProjection,
            Name = "V2 - Read",
            Description = string.Empty,
            FallbackDesiredState = "subscribed"
        });
    }

    private void RegisterPbsMartenProjection()
    {
        _martenProjections.Add(new ProjectionDetail
        {
            Id = WellKnownProjectionStateNames.RoadNetworkChangesPbsProjection,
            Name = "V2 - PBS",
            Description = string.Empty,
            FallbackDesiredState = "subscribed"
        });
    }

    // Listed so the rebuild it is doing can be followed: whoever promotes it judges from here whether it got far enough.
    private void RegisterPbsShadowMartenProjection()
    {
        _martenProjections.Add(new ProjectionDetail
        {
            Id = WellKnownProjectionStateNames.RoadNetworkChangesPbsTempProjection,
            Name = "V2 - PBS (shadow rebuild)",
            Description = "Vult het schaduwschema RoadRegistryPbsTemp; zet Projections:Pbs:Shadow:Enabled uit en promoveer via POST projections/RoadNetworkChangesPbsProjection/promote.",
            FallbackDesiredState = "subscribed"
        });
    }

    private void RegisterWmsWfsV2ShadowMartenProjection()
    {
        _martenProjections.Add(new ProjectionDetail
        {
            Id = WellKnownProjectionStateNames.RoadNetworkChangesWmsWfsV2TempProjection,
            Name = "V2 - WMS/WFS (shadow rebuild)",
            Description = "Vult het schaduwschema roadTemp; zet Projections:WmsWfsV2:Shadow:Enabled uit en promoveer via POST projections/RoadNetworkChangesWmsWfsV2Projection/promote.",
            FallbackDesiredState = "subscribed"
        });
    }

    private void RegisterWmsWfsV2MartenProjection()
    {
        _martenProjections.Add(new ProjectionDetail
        {
            Id = WellKnownProjectionStateNames.RoadNetworkChangesWmsWfsV2Projection,
            Name = "V2 - WMS/WFS",
            Description = string.Empty,
            FallbackDesiredState = "subscribed"
        });

        _martenProjections.Add(new ProjectionDetail
        {
            Id = WellKnownProjectionStateNames.RoadNetworkChangesWmsWfsV1InwinningProjection,
            Name = "V1 - WMS/WFS ingewonnen",
            Description = "Markeert de ingewonnen wegsegmenten en wegknopen in de V1 WMS/WFS als IsV2; wordt verwijderd als er geen V1-data meer is.",
            FallbackDesiredState = "subscribed"
        });
    }

    private void RegisterIntegrationV1MartenProjection()
    {
        _martenProjections.Add(new ProjectionDetail
        {
            Id = WellKnownProjectionStateNames.RoadNetworkChangesIntegrationV1Projection,
            Name = "V1 - Integratie",
            Description = string.Empty,
            FallbackDesiredState = "subscribed"
        });
    }

    private void RegisterIntegrationV1ShadowMartenProjection()
    {
        _martenProjections.Add(new ProjectionDetail
        {
            Id = WellKnownProjectionStateNames.RoadNetworkChangesIntegrationV1TempProjection,
            Name = "V1 - Integratie (shadow rebuild)",
            Description = "Vult het schaduwschema integration_road_v1_temp; zet Projections:IntegrationV1:Shadow:Enabled uit en promoveer via POST projections/RoadNetworkChangesIntegrationV1Projection/promote.",
            FallbackDesiredState = "subscribed"
        });
    }

    private void RegisterIntegrationV2ShadowMartenProjection()
    {
        _martenProjections.Add(new ProjectionDetail
        {
            Id = WellKnownProjectionStateNames.RoadNetworkChangesIntegrationV2TempProjection,
            Name = "V2 - Integratie (shadow rebuild)",
            Description = "Vult het schaduwschema integration_road_v2_temp; zet Projections:IntegrationV2:Shadow:Enabled uit en promoveer via POST projections/RoadNetworkChangesIntegrationV2Projection/promote.",
            FallbackDesiredState = "subscribed"
        });
    }

    private void RegisterIntegrationV2MartenProjection()
    {
        _martenProjections.Add(new ProjectionDetail
        {
            Id = WellKnownProjectionStateNames.RoadNetworkChangesIntegrationV2Projection,
            Name = "V2 - Integratie",
            Description = string.Empty,
            FallbackDesiredState = "subscribed"
        });
    }

    private void RegisterProjection<TContext>(ProjectionDetail projectionDetail) where TContext : DbContext
    {
        var connectionString = _configuration.GetRequiredConnectionString(projectionDetail.WellKnownConnectionName);

        var dbContextOptionsBuilder = new DbContextOptionsBuilder<TContext>();
        if (connectionString.Contains("host=", StringComparison.InvariantCultureIgnoreCase))
        {
            dbContextOptionsBuilder
                .UseNpgsql(connectionString, o => o
                    .EnableRetryOnFailure()
                    .UseNetTopologySuite());
        }
        else
        {
            dbContextOptionsBuilder
                .UseSqlServer(connectionString, o => o
                    .EnableRetryOnFailure()
                    .UseNetTopologySuite());
        }

        var ctxFactory = (Func<DbContext>)(() =>
            (DbContext)Activator.CreateInstance(typeof(TContext), dbContextOptionsBuilder.Options)!);

        _listOfProjections.Add(projectionDetail, ctxFactory);
    }
}
