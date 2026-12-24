namespace RoadRegistry.Projections.IntegrationTests.Projections.IntegrationV2;

using BackOffice;
using FluentAssertions;
using Infrastructure;
using JasperFx.Events;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using NetTopologySuite.Geometries;
using RoadRegistry.IntegrationV2.Projections;
using RoadRegistry.IntegrationV2.Schema;
using RoadRegistry.IntegrationV2.Schema.Records;
using RoadRegistry.ValueObjects;

[Collection(nameof(DockerFixtureCollection))]
public class UnjustifiedObjectsIntegrationV2ProjectionTests : IClassFixture<DatabaseFixture>
{
    private readonly DatabaseFixture _databaseFixture;

    public UnjustifiedObjectsIntegrationV2ProjectionTests(DatabaseFixture databaseFixture)
    {
        _databaseFixture = databaseFixture;
    }

    // The derived tables against PostGIS: the spatial queries run in the database there, and have to see the rows of
    // the batch that are not saved yet as well as the ones that are.
    [Fact]
    public async Task WhenRoadsChangeAroundAValidatieknoop_ThenTheUnjustifiedRowsFollow()
    {
        await Migrate();
        var dbContextFactory = new DbContextFactory(_databaseFixture.ConnectionString);
        var projection = new UnjustifiedObjectsIntegrationV2Projection();
        var factory = new GeometryFactory(new PrecisionModel(), 3812);
        var now = NodaTime.Instant.FromUtc(2026, 12, 24, 10, 0);
        var gerealiseerd = RoadSegmentStatusV2.Gerealiseerd.Translation.Identifier;

        async Task Batch(Func<IntegrationV2Context, Task> change)
        {
            await using var context = dbContextFactory.CreateDbContext();
            context.ChangeTracker.AutoDetectChangesEnabled = false;
            await change(context);
            await projection.CompleteBatchAsync(context, [new Event<object>(new object())], CancellationToken.None);
            context.ChangeTracker.DetectChanges();
            await context.SaveChangesAsync();
        }

        RoadNodeRecord Node(int id, double x, double y, RoadNodeTypeV2 type)
        {
            var record = new RoadNodeRecord { Id = id, TypeId = type.Translation.Identifier, TypeLabel = type.Translation.Name };
            record.SetGeometry(factory.CreatePoint(new Coordinate(x, y)));
            record.SetCreatedOn(now);
            record.SetVersion(now, "test");
            return record;
        }

        RoadSegmentRecord Segment(int id, int? startNodeId, int? endNodeId, params (double X, double Y)[] coordinates)
        {
            var line = factory.CreateLineString(coordinates.Select(c => new Coordinate(c.X, c.Y)).ToArray());
            RoadSegmentAttributeValue<int>[] both = [new() { FromPosition = 0, ToPosition = line.Length, Value = RoadSegmentTrafficDirection.Both.Translation.Identifier }];
            var record = new RoadSegmentRecord
            {
                Id = id,
                StatusId = gerealiseerd,
                StatusLabel = RoadSegmentStatusV2.Gerealiseerd.Translation.Name,
                StartNodeId = startNodeId,
                EndNodeId = endNodeId,
                Attributes = new RoadSegmentAttributesRecord { CarTrafficDirection = both, BikeTrafficDirection = both, PedestrianTrafficDirection = both }
            };
            record.SetGeometry(factory.CreateMultiLineString([line]));
            record.SetCreatedOn(now);
            record.SetVersion(now, "test");
            return record;
        }

        async Task<List<int>> UnjustifiedRoadNodes()
        {
            await using var context = dbContextFactory.CreateDbContext();
            return await context.UnjustifiedValidationRoadNodes.Where(x => x.RoadNodeId >= 9000).Select(x => x.RoadNodeId).ToListAsync();
        }

        async Task<List<int>> UnjustifiedGradeJunctions()
        {
            await using var context = dbContextFactory.CreateDbContext();
            return await context.UnjustifiedGradeJunctions.Where(x => x.GradeJunctionId >= 9000).Select(x => x.GradeJunctionId).ToListAsync();
        }

        // 9001 --9001-- 9002 --9002-- 9003.
        await Batch(context =>
        {
            context.RoadNodes.AddRange(
                Node(9001, 9000, 9000, RoadNodeTypeV2.EchteKnoop),
                Node(9002, 9010, 9000, RoadNodeTypeV2.Validatieknoop),
                Node(9003, 9020, 9000, RoadNodeTypeV2.EchteKnoop));
            context.RoadSegments.AddRange(
                Segment(9001, 9001, 9002, (9000, 9000), (9010, 9000)),
                Segment(9002, 9002, 9003, (9010, 9000), (9020, 9000)));
            return Task.CompletedTask;
        });
        (await UnjustifiedRoadNodes()).Should().Equal(9002);

        // A road that crosses both, with a gelijkgrondse kruising on the first crossing.
        await Batch(context =>
        {
            context.RoadSegments.Add(Segment(9003, null, null, (9005, 8995), (9005, 9005), (9015, 9005), (9015, 8995)));
            var junction = new GradeJunctionRecord { Id = 9001, RoadSegmentId1 = 9001, RoadSegmentId2 = 9003, Geometry = factory.CreatePoint(new Coordinate(9005, 9000)) };
            junction.SetCreatedOn(now);
            junction.SetVersion(now, "test");
            context.GradeJunctions.Add(junction);
            return Task.CompletedTask;
        });
        (await UnjustifiedRoadNodes()).Should().BeEmpty();
        (await UnjustifiedGradeJunctions()).Should().Equal(9001);

        // Gone again: the validatieknoop is unjustified once more, the junction no longer has two roads.
        await Batch(async context => (await context.RoadSegments.FindAsync(9003))!.IsRemoved = true);
        (await UnjustifiedRoadNodes()).Should().Equal(9002);
        (await UnjustifiedGradeJunctions()).Should().BeEmpty();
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
