namespace RoadRegistry.Projections.IntegrationTests.Projections.IntegrationV2;

using BackOffice;
using FluentAssertions;
using Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using RoadRegistry.IntegrationV2.Projections;
using RoadRegistry.IntegrationV2.Schema;
using RoadRegistry.RoadSegment.Events.V2;
using RoadRegistry.Tests.AggregateTests;

// The read model in a real PostgreSQL: the migrations create it and the projection fills it, catch-up included.
[Collection(nameof(DockerFixtureCollection))]
public class RoadNetworkChangesIntegrationV2ProjectionTests : IClassFixture<DatabaseFixture>
{
    private readonly DatabaseFixture _databaseFixture;

    public RoadNetworkChangesIntegrationV2ProjectionTests(DatabaseFixture databaseFixture)
    {
        _databaseFixture = databaseFixture;
    }

    [Fact]
    public async Task WhenRoadSegmentsAreAddedChangedAndRemoved_ThenTheReadModelFollows()
    {
        await Migrate();
        var testData = new RoadNetworkTestDataV2();
        var dbContextFactory = new DbContextFactory(_databaseFixture.ConnectionString);

        await new MartenProjectionIntegrationTestRunner(_databaseFixture)
            .ConfigureRoadNetworkChangesProjection(new RoadNetworkChangesIntegrationV2Projection(1000, NullLoggerFactory.Instance, dbContextFactory))
            .ProjectionWaitTimeout(TimeSpan.FromSeconds(60))
            .Given(testData.Segment1StartNodeAdded, testData.Segment1EndNodeAdded, testData.Segment1Added, testData.Segment2Added)
            .Given(
                new RoadSegmentWasChanged
                {
                    RoadSegmentId = testData.Segment1Added.RoadSegmentId,
                    Morphology = testData.Segment1Added.Morphology,
                    Provenance = testData.Segment1Added.Provenance
                },
                new RoadSegmentWasRemoved
                {
                    RoadSegmentId = testData.Segment2Added.RoadSegmentId,
                    Provenance = testData.Segment2Added.Provenance
                })
            .Expect(async (_, _) =>
            {
                await using var context = dbContextFactory.CreateDbContext();

                (await context.RoadNodes.CountAsync()).Should().Be(2);

                var segments = await context.RoadSegments
                    .OrderBy(x => x.Id)
                    .ToListAsync();
                segments.Select(x => (x.Id, x.IsRemoved)).Should().Equal((1, false), (2, true));
                segments[0].Attributes.Morphology.Should().HaveCount(testData.Segment1Added.Morphology.Values.Count);
                segments[0].Attributes.CarTrafficDirection.Should().NotBeEmpty();
                segments[0].Geometry.SRID.Should().Be(3812);
                segments[0].CreatedOnTimestamp.Should().BeCloseTo(testData.Segment1Added.Provenance.Timestamp.ToDateTimeOffset(), TimeSpan.FromMilliseconds(1));
                segments[1].Attributes.StreetNameId.Should().NotBeEmpty();

                // How a query on the json document, such as a suspicious case, gets to a street name.
                var linkedToStreetName = await context.Database
                    .SqlQuery<int>($"""
                        SELECT DISTINCT rs.id AS "Value"
                        FROM integration_road_v2.road_segment_latest_items rs
                        CROSS JOIN jsonb_array_elements(rs.attributes -> 'streetNameId') sn
                        WHERE (sn ->> 'value')::int = {testData.Segment1Added.StreetNameId.Values.First().Value.ToInt32()}
                        """)
                    .ToListAsync();
                linkedToStreetName.Should().Contain(1);

                // One version per event, each with the attributes the road segment had then.
                (await context.RoadNodeVersions.CountAsync()).Should().Be(2);
                var versions = await context.RoadSegmentVersions.OrderBy(x => x.Position).ToListAsync();
                versions.Select(x => (x.Id, x.IsRemoved)).Should().BeEquivalentTo([(1, false), (1, false), (2, false), (2, true)]);
                versions.Select(x => x.Position).Should().OnlyHaveUniqueItems();
                versions.Should().OnlyContain(x => x.Attributes.StreetNameId.Count > 0 && x.Geometry.SRID == 3812);

                (await context.ProjectionStates.SingleAsync()).Position.Should().BeGreaterThan(0);
            });
    }

    private async Task Migrate()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection([
                new KeyValuePair<string, string?>($"ConnectionStrings:{WellKnownConnectionNames.IntegrationProjectionsAdmin}", _databaseFixture.ConnectionString)
            ])
            .Build();

        IDbMigratorFactory factory = new IntegrationV2ContextMigratorFactory();
        await factory.CreateMigrator(configuration, NullLoggerFactory.Instance).MigrateAsync(CancellationToken.None);
    }

    private sealed class DbContextFactory(string connectionString) : IDbContextFactory<IntegrationV2Context>
    {
        // Configured the way the Projector does it.
        public IntegrationV2Context CreateDbContext()
        {
            return new IntegrationV2Context(new DbContextOptionsBuilder<IntegrationV2Context>()
                .UseNpgsql(connectionString, o => o
                    .EnableRetryOnFailure()
                    .UseNetTopologySuite())
                .Options);
        }
    }
}
