namespace RoadRegistry.Projections.IntegrationTests.Projections.IntegrationV1;

using BackOffice;
using Be.Vlaanderen.Basisregisters.ProjectionHandling.Runner.ProjectionStates;
using FluentAssertions;
using Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using RoadRegistry.Extensions;
using RoadRegistry.IntegrationV1.Projections;
using RoadRegistry.IntegrationV1.Schema;
using RoadRegistry.IntegrationV1.Schema.Records;
using RoadRegistry.Projector.Infrastructure;
using RoadRegistry.RoadSegment;
using RoadRegistry.RoadSegment.Events.V1;
using RoadRegistry.RoadSegment.Events.V1.ValueObjects;
using RoadRegistry.Tests.AggregateTests;
using RoadRegistry.ValueObjects;

// The shadow read model in a real PostgreSQL: created from the model, filled by the shadow projection, and promoted.
[Collection(nameof(DockerFixtureCollection))]
public class IntegrationV1ShadowReadModelTests : IClassFixture<DatabaseFixture>
{
    private const string Live = WellKnownSchemas.IntegrationV1Schema;
    private const string Shadow = WellKnownSchemas.IntegrationV1TempSchema;
    private const string LiveProjection = nameof(RoadNetworkChangesIntegrationV1Projection);
    private const string ShadowProjection = nameof(RoadNetworkChangesIntegrationV1TempProjection);

    private readonly DatabaseFixture _databaseFixture;

    public IntegrationV1ShadowReadModelTests(DatabaseFixture databaseFixture)
    {
        _databaseFixture = databaseFixture;
    }

    [Fact]
    public async Task WhenPromoted_ThenTheLiveTablesHoldWhatTheShadowProjectedAndKeepWhatStandsOnThem()
    {
        await Migrate();
        var testData = new RoadNetworkTestDataV2();
        var live = new DbContextFactory(_databaseFixture.ConnectionString, schema: null);
        var shadow = new DbContextFactory(_databaseFixture.ConnectionString, Shadow);

        // What the live read model holds before, and what stands on it.
        await using (var context = live.CreateDbContext())
        {
            context.MigratedObjects.Add(new MigratedObjectRecord { ObjectType = "road_node", Id = 99 });
            context.ProjectionStates.Add(new ProjectionStateItem { Name = LiveProjection, Position = 1 });
            await context.SaveChangesAsync();
        }
        await Execute($"CREATE VIEW {Live}.segment_ids AS SELECT id FROM {Live}.road_segment_latest_items;");

        await new TempSchemaBootstrapper([(Shadow, () => shadow.CreateDbContext())], NullLogger<TempSchemaBootstrapper>.Instance)
            .MigrateAsync(CancellationToken.None);

        // A table with an identity, in both: the read model has none yet.
        foreach (var schema in new[] { Live, Shadow })
        {
            await Execute($"CREATE TABLE {schema}.numbered (id int GENERATED ALWAYS AS IDENTITY PRIMARY KEY, name text);");
        }
        await Execute($"INSERT INTO {Shadow}.numbered (name) VALUES ('a'), ('b');");

        var promoter = new PostgreSqlShadowReadModelPromoter(
            new ShadowReadModel("IntegrationV1", WellKnownConnectionNames.IntegrationProjections, Live, Shadow, LiveProjection, ShadowProjection, MigrationTables.Integration),
            shadowEnabled: false,
            _databaseFixture.ConnectionString,
            _databaseFixture.ConnectionString,
            NullLogger<PostgreSqlShadowReadModelPromoter>.Instance);

        long shadowPosition = 0;
        await new MartenProjectionIntegrationTestRunner(_databaseFixture)
            .ConfigureRoadNetworkChangesProjection(new RoadNetworkChangesIntegrationV1TempProjection(1000, NullLoggerFactory.Instance, shadow))
            .ProjectionWaitTimeout(TimeSpan.FromSeconds(60))
            .Given<RoadSegment, RoadSegmentId>(testData.Segment1Added.RoadSegmentId, Added(testData.Segment1Added))
            .Expect(async (_, _) =>
            {
                await using var context = shadow.CreateDbContext();

                (await context.RoadSegments.CountAsync()).Should().Be(1);
                shadowPosition = (await context.ProjectionStates.SingleAsync()).Position;
            });

        await using (var context = live.CreateDbContext())
        {
            (await context.RoadSegments.CountAsync()).Should().Be(0, "the shadow projection writes to its own schema");
        }

        var decision = await promoter.DecideAsync(CancellationToken.None);
        decision.Promote.Should().BeTrue(decision.Reason);

        await promoter.PromoteAndDescribeAsync(CancellationToken.None);

        await using (var context = live.CreateDbContext())
        {
            var segment = (await context.RoadSegments.Include(x => x.Lanes).ToListAsync()).Should().ContainSingle().Subject;
            segment.Id.Should().Be(testData.Segment1Added.RoadSegmentId.ToInt32());
            segment.Geometry.SRID.Should().Be(31370);
            segment.Lanes.Should().ContainSingle();

            // The versions are promoted with the rest, the road segment before what hangs under it.
            var version = (await context.RoadSegmentVersions.Include(x => x.Lanes).ToListAsync()).Should().ContainSingle().Subject;
            version.Id.Should().Be(segment.Id);
            version.Lanes.Should().ContainSingle().Which.Position.Should().Be(version.Position);

            (await context.MigratedObjects.CountAsync()).Should().Be(0, "what the live read model held is replaced");

            var state = (await context.ProjectionStates.ToListAsync()).Should().ContainSingle().Subject;
            state.Name.Should().Be(LiveProjection);
            state.Position.Should().Be(shadowPosition).And.BeGreaterThan(1);
        }

        (await Scalar<long>($"SELECT count(*) FROM {Live}.segment_ids;")).Should().Be(1, "the view still stands on the live table");
        (await Scalar<int>($"INSERT INTO {Live}.numbered (name) VALUES ('c') RETURNING id;")).Should().Be(3, "the identity continues after what was copied");
        (await Scalar<long>($"SELECT count(*) FROM information_schema.schemata WHERE schema_name = '{Shadow}';")).Should().Be(0);

        var shards = await Scalar<string>($"SELECT string_agg(name, ',') FROM {WellKnownSchemas.MartenEventStore}.mt_event_progression WHERE name LIKE '%IntegrationV1%';");
        shards.Should().Be($"{LiveProjection}:All");

        (await promoter.IsPromotionPendingAsync(CancellationToken.None)).Should().BeFalse();
    }

    private async Task Execute(string sql)
    {
        await using var connection = new NpgsqlConnection(_databaseFixture.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<T> Scalar<T>(string sql)
    {
        await using var connection = new NpgsqlConnection(_databaseFixture.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return (T)(await command.ExecuteScalarAsync())!;
    }

    private static RoadSegmentAdded Added(RoadRegistry.RoadSegment.Events.V2.RoadSegmentWasAdded segment)
    {
        var id = segment.RoadSegmentId.ToInt32();
        return new RoadSegmentAdded
        {
            RoadSegmentId = id,
            TemporaryId = id,
            Version = 1,
            GeometryVersion = 1,
            Geometry = segment.Geometry.EnsureLambert72(),
            StartNodeId = 1,
            EndNodeId = 2,
            GeometryDrawMethod = RoadSegmentGeometryDrawMethod.Measured,
            Status = RoadSegmentStatus.InUse,
            Morphology = RoadSegmentMorphology.Motorway,
            Category = RoadSegmentCategory.EuropeanMainRoad,
            AccessRestriction = RoadSegmentAccessRestriction.PublicRoad,
            MaintenanceAuthority = new MaintenanceAuthority { Code = "44021", Name = "Gent" },
            LeftSide = new RoadSegmentSideAttributes { StreetNameId = 123 },
            RightSide = new RoadSegmentSideAttributes { StreetNameId = null },
            Lanes = [new RoadSegmentLaneAttributes { AttributeId = id, AsOfGeometryVersion = 1, FromPosition = 0, ToPosition = 1, Count = 2, Direction = RoadSegmentLaneDirection.Forward }],
            Surfaces = [],
            Widths = [],
            Provenance = segment.Provenance
        };
    }

    private async Task Migrate()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection([
                new KeyValuePair<string, string?>($"ConnectionStrings:{WellKnownConnectionNames.IntegrationProjectionsAdmin}", _databaseFixture.ConnectionString)
            ])
            .Build();

        IDbMigratorFactory factory = new IntegrationV1ContextMigratorFactory();
        await factory.CreateMigrator(configuration, NullLoggerFactory.Instance).MigrateAsync(CancellationToken.None);
    }

    // Configured the way the Projector does it.
    private sealed class DbContextFactory(string connectionString, string? schema) : IDbContextFactory<IntegrationV1Context>
    {
        public IntegrationV1Context CreateDbContext()
        {
            var options = new DbContextOptionsBuilder<IntegrationV1Context>()
                .UseNpgsql(connectionString, o => o
                    .EnableRetryOnFailure()
                    .UseNetTopologySuite());

            return new IntegrationV1Context(schema is null ? options.Options : options.UseSchema(schema).Options);
        }
    }
}
