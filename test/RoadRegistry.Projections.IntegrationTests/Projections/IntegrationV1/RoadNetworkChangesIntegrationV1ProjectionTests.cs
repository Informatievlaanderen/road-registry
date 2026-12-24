namespace RoadRegistry.Projections.IntegrationTests.Projections.IntegrationV1;

using BackOffice;
using FluentAssertions;
using Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using RoadRegistry.Extensions;
using RoadRegistry.IntegrationV1.Projections;
using RoadRegistry.IntegrationV1.Schema;
using RoadRegistry.RoadSegment;
using RoadRegistry.RoadSegment.Events.V1;
using RoadRegistry.RoadSegment.Events.V1.ValueObjects;
using RoadRegistry.RoadSegment.Events.V2;
using RoadRegistry.Tests.AggregateTests;
using RoadRegistry.ValueObjects;

// The read model in a real PostgreSQL: the migrations create it and the projection fills it, and empties it again of
// what is ingewonnen.
[Collection(nameof(DockerFixtureCollection))]
public class RoadNetworkChangesIntegrationV1ProjectionTests : IClassFixture<DatabaseFixture>
{
    private readonly DatabaseFixture _databaseFixture;

    public RoadNetworkChangesIntegrationV1ProjectionTests(DatabaseFixture databaseFixture)
    {
        _databaseFixture = databaseFixture;
    }

    [Fact]
    public async Task WhenOneOfTwoRoadSegmentsIsRemovedByTheInwinning_ThenOnlyTheOtherIsLeft()
    {
        await Migrate();
        var testData = new RoadNetworkTestDataV2();
        var dbContextFactory = new DbContextFactory(_databaseFixture.ConnectionString);

        await new MartenProjectionIntegrationTestRunner(_databaseFixture)
            .ConfigureRoadNetworkChangesProjection(new RoadNetworkChangesIntegrationV1Projection(1000, NullLoggerFactory.Instance, dbContextFactory))
            .ProjectionWaitTimeout(TimeSpan.FromSeconds(60))
            .Given<RoadSegment, RoadSegmentId>(testData.Segment1Added.RoadSegmentId, Added(testData.Segment1Added))
            .Given<RoadSegment, RoadSegmentId>(testData.Segment2Added.RoadSegmentId, Added(testData.Segment2Added))
            .Given<RoadSegment, RoadSegmentId>(testData.Segment2Added.RoadSegmentId, new RoadSegmentWasRemovedBecauseOfMigration
            {
                RoadSegmentId = testData.Segment2Added.RoadSegmentId,
                Geometry = testData.Segment2Added.Geometry,
                StartNodeId = testData.Segment2Added.StartNodeId,
                EndNodeId = testData.Segment2Added.EndNodeId,
                Provenance = testData.Segment2Added.Provenance
            })
            .Expect(async (_, _) =>
            {
                await using var context = dbContextFactory.CreateDbContext();

                var segment = (await context.RoadSegments.Include(x => x.Lanes).ToListAsync()).Should().ContainSingle().Subject;
                segment.Id.Should().Be(testData.Segment1Added.RoadSegmentId.ToInt32());
                segment.Geometry.SRID.Should().Be(31370);
                segment.Lanes.Should().ContainSingle();

                // The history of what is gone stays, closed by a version that says so.
                var versions = await context.RoadSegmentVersions.Include(x => x.Lanes).OrderBy(x => x.Position).ToListAsync();
                versions.Select(x => (x.Id, x.IsMigrated, x.IsRemoved)).Should().BeEquivalentTo([(1, false, false), (2, false, false), (2, true, true)]);
                versions.Select(x => x.Position).Should().OnlyHaveUniqueItems();
                versions.Should().OnlyContain(x => x.Lanes.Count == 1 && x.Lanes[0].Position == x.Position && x.Geometry.SRID == 31370);
                versions.Last().IsMigrated.Should().BeTrue();

                (await context.ProjectionStates.SingleAsync()).Position.Should().BeGreaterThan(0);
            });
    }

    private static RoadSegmentAdded Added(RoadSegmentWasAdded segment)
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

    private sealed class DbContextFactory(string connectionString) : IDbContextFactory<IntegrationV1Context>
    {
        // Configured the way the Projector does it.
        public IntegrationV1Context CreateDbContext()
        {
            return new IntegrationV1Context(new DbContextOptionsBuilder<IntegrationV1Context>()
                .UseNpgsql(connectionString, o => o
                    .EnableRetryOnFailure()
                    .UseNetTopologySuite())
                .Options);
        }
    }
}
