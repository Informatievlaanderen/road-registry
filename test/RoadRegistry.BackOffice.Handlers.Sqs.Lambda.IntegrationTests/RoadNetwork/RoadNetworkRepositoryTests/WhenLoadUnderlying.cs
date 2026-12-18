namespace RoadRegistry.BackOffice.Handlers.Sqs.Lambda.IntegrationTests.RoadNetwork.RoadNetworkRepositoryTests;

using AutoFixture;
using FluentAssertions;
using GradeSeparatedJunction;
using Marten;
using Microsoft.Extensions.DependencyInjection;
using NetTopologySuite.Geometries;
using RoadNode;
using RoadRegistry.Extensions;
using RoadRegistry.GradeJunction;
using RoadRegistry.Infrastructure.MartenDb;
using RoadSegment;
using ScopedRoadNetwork;
using ScopedRoadNetwork.ValueObjects;
using Xunit.Abstractions;

[Collection(nameof(DockerFixtureCollection))]
public class WhenLoadUnderlying : RoadNetworkIntegrationTest
{
    public WhenLoadUnderlying(DatabaseFixture databaseFixture, ITestOutputHelper testOutputHelper)
        : base(databaseFixture, testOutputHelper)
    {
    }

    [Fact]
    public async Task WithNoGeometryAndNoIds_ThenException()
    {
        // Arrange
        var sp = await BuildServiceProvider();

        // Act
        var act = () => LoadUnderlyingIds(sp);

        // Assert
        await act.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task WithGeometry_ThenIntersecting()
    {
        // Arrange
        var sp = await BuildServiceProvider();

        var store = sp.GetRequiredService<IDocumentStore>();

        await using (var session = store.LightweightSession())
        {
            var roadSegmentIntersecting = TestData.Fixture.Create<RoadRegistry.RoadSegment.Events.V2.RoadSegmentWasAdded>() with
            {
                RoadSegmentId = new RoadSegmentId(1),
                Geometry = BuildRoadSegmentGeometry(0, 0, 10, 0),
                StartNodeId = new RoadNodeId(1),
                EndNodeId = new RoadNodeId(2)
            };
            var roadSegmentNotIntersecting = TestData.Fixture.Create<RoadRegistry.RoadSegment.Events.V2.RoadSegmentWasAdded>() with
            {
                RoadSegmentId = new RoadSegmentId(2),
                Geometry = BuildRoadSegmentGeometry(0, 100, 10, 100)
            };
            var gradeSeparatedJunctionIntersecting = TestData.Fixture.Create<RoadRegistry.GradeSeparatedJunction.Events.V2.GradeSeparatedJunctionWasAdded>() with
            {
                GradeSeparatedJunctionId = new GradeSeparatedJunctionId(1),
                LowerRoadSegmentId = roadSegmentIntersecting.RoadSegmentId
            };
            var gradeJunctionIntersecting = TestData.Fixture.Create<RoadRegistry.GradeJunction.Events.V2.GradeJunctionWasAdded>() with
            {
                GradeJunctionId = new GradeJunctionId(1),
                RoadSegmentId1 = roadSegmentIntersecting.RoadSegmentId
            };

            session.Events.AppendOrStartStream(StreamKeyFactory.Create(typeof(RoadSegment), roadSegmentIntersecting.RoadSegmentId), roadSegmentIntersecting);
            session.Events.AppendOrStartStream(StreamKeyFactory.Create(typeof(RoadSegment), roadSegmentNotIntersecting.RoadSegmentId), roadSegmentNotIntersecting);
            session.Events.AppendOrStartStream(StreamKeyFactory.Create(typeof(GradeSeparatedJunction), gradeSeparatedJunctionIntersecting.GradeSeparatedJunctionId), gradeSeparatedJunctionIntersecting);
            session.Events.AppendOrStartStream(StreamKeyFactory.Create(typeof(GradeJunction), gradeJunctionIntersecting.GradeJunctionId), gradeJunctionIntersecting);

            AppendRoadNodes(session, 1, 2);

            await session.SaveChangesAsync();
        }

        var requestGeometry = BuildRoadSegmentGeometry(5, -5, 5, 5).Value;

        // Act
        var ids = await LoadUnderlyingIds(sp, requestGeometry);

        // Assert
        var expectedIds = new RoadNetworkIds(
            [new(1), new(2)],
            [new(1)],
            [new(1)],
            [new(1)]);
        ids.Should().BeEquivalentTo(expectedIds);
    }

    [Fact]
    public async Task GivenJunctions_WithGeometryAndJunctionIsPartiallyOutside_ThenOnlyRetrieveSegmentsInsideGeometry()
    {
        // Arrange
        var sp = await BuildServiceProvider();

        var store = sp.GetRequiredService<IDocumentStore>();

        await using (var session = store.LightweightSession())
        {
            var roadSegmentIntersecting = TestData.Fixture.Create<RoadRegistry.RoadSegment.Events.V2.RoadSegmentWasAdded>() with
            {
                RoadSegmentId = new RoadSegmentId(1),
                Geometry = BuildRoadSegmentGeometry(0, 0, 10, 0),
                StartNodeId = new RoadNodeId(1),
                EndNodeId = new RoadNodeId(2)
            };
            var roadSegmentNotIntersecting = TestData.Fixture.Create<RoadRegistry.RoadSegment.Events.V2.RoadSegmentWasAdded>() with
            {
                RoadSegmentId = new RoadSegmentId(2),
                Geometry = BuildRoadSegmentGeometry(0, 100, 10, 100)
            };
            var gradeSeparatedJunctionCompleteInside = TestData.Fixture.Create<RoadRegistry.GradeSeparatedJunction.Events.V2.GradeSeparatedJunctionWasAdded>() with
            {
                GradeSeparatedJunctionId = new GradeSeparatedJunctionId(1),
                LowerRoadSegmentId = roadSegmentIntersecting.RoadSegmentId,
                UpperRoadSegmentId = roadSegmentIntersecting.RoadSegmentId
            };
            var gradeSeparatedJunctionPartiallyInside = TestData.Fixture.Create<RoadRegistry.GradeSeparatedJunction.Events.V2.GradeSeparatedJunctionWasAdded>() with
            {
                GradeSeparatedJunctionId = new GradeSeparatedJunctionId(2),
                LowerRoadSegmentId = roadSegmentIntersecting.RoadSegmentId,
                UpperRoadSegmentId = roadSegmentNotIntersecting.RoadSegmentId
            };
            var gradeSeparatedJunctionCompleteOutside = TestData.Fixture.Create<RoadRegistry.GradeSeparatedJunction.Events.V2.GradeSeparatedJunctionWasAdded>() with
            {
                GradeSeparatedJunctionId = new GradeSeparatedJunctionId(3),
                LowerRoadSegmentId = roadSegmentNotIntersecting.RoadSegmentId,
                UpperRoadSegmentId = roadSegmentNotIntersecting.RoadSegmentId
            };
            var gradeJunctionCompleteInside = TestData.Fixture.Create<RoadRegistry.GradeJunction.Events.V2.GradeJunctionWasAdded>() with
            {
                GradeJunctionId = new GradeJunctionId(1),
                RoadSegmentId1 = roadSegmentIntersecting.RoadSegmentId,
                RoadSegmentId2 = roadSegmentIntersecting.RoadSegmentId
            };
            var gradeJunctionPartiallyInside = TestData.Fixture.Create<RoadRegistry.GradeJunction.Events.V2.GradeJunctionWasAdded>() with
            {
                GradeJunctionId = new GradeJunctionId(2),
                RoadSegmentId1 = roadSegmentIntersecting.RoadSegmentId,
                RoadSegmentId2 = roadSegmentNotIntersecting.RoadSegmentId
            };
            var gradeJunctionCompleteOutside = TestData.Fixture.Create<RoadRegistry.GradeJunction.Events.V2.GradeJunctionWasAdded>() with
            {
                GradeJunctionId = new GradeJunctionId(3),
                RoadSegmentId1 = roadSegmentNotIntersecting.RoadSegmentId,
                RoadSegmentId2 = roadSegmentNotIntersecting.RoadSegmentId
            };

            session.Events.AppendOrStartStream(StreamKeyFactory.Create(typeof(RoadSegment), roadSegmentIntersecting.RoadSegmentId), roadSegmentIntersecting);
            session.Events.AppendOrStartStream(StreamKeyFactory.Create(typeof(RoadSegment), roadSegmentNotIntersecting.RoadSegmentId), roadSegmentNotIntersecting);
            session.Events.AppendOrStartStream(StreamKeyFactory.Create(typeof(GradeSeparatedJunction), gradeSeparatedJunctionCompleteInside.GradeSeparatedJunctionId), gradeSeparatedJunctionCompleteInside);
            session.Events.AppendOrStartStream(StreamKeyFactory.Create(typeof(GradeSeparatedJunction), gradeSeparatedJunctionPartiallyInside.GradeSeparatedJunctionId), gradeSeparatedJunctionPartiallyInside);
            session.Events.AppendOrStartStream(StreamKeyFactory.Create(typeof(GradeSeparatedJunction), gradeSeparatedJunctionCompleteOutside.GradeSeparatedJunctionId), gradeSeparatedJunctionCompleteOutside);
            session.Events.AppendOrStartStream(StreamKeyFactory.Create(typeof(GradeJunction), gradeJunctionCompleteInside.GradeJunctionId), gradeJunctionCompleteInside);
            session.Events.AppendOrStartStream(StreamKeyFactory.Create(typeof(GradeJunction), gradeJunctionPartiallyInside.GradeJunctionId), gradeJunctionPartiallyInside);
            session.Events.AppendOrStartStream(StreamKeyFactory.Create(typeof(GradeJunction), gradeJunctionCompleteOutside.GradeJunctionId), gradeJunctionCompleteOutside);

            AppendRoadNodes(session, 1, 2);

            await session.SaveChangesAsync();
        }

        var requestGeometry = BuildRoadSegmentGeometry(5, -5, 5, 5).Value;

        // Act
        var ids = await LoadUnderlyingIds(sp, requestGeometry);

        // Assert
        var expectedIds = new RoadNetworkIds(
            [new(1), new(2)],
            [new(1)],
            [new(1), new(2)],
            [new(1), new (2)]);
        ids.Should().BeEquivalentTo(expectedIds);
    }

    // Two neighbouring municipalities are collected independently. The upload that lands first merges a road that
    // runs across their border, which retires the road segment it took over and removes the road node the two met
    // at. The second upload was prepared against the extract from before that: it still names that road node, and
    // the migration has to see it - as removed, so ResolveNeighbourMerges can cut the upload back, and not as
    // missing, which refuses the upload with "de eind wegknoop van het wegsegment ontbreekt" (GAWR-7827).
    //
    // Seeing it means loading it, and that is where this comes apart. A road node is reached through the road
    // segments that point at it, and after the merge nothing does: the merged road segment runs to the border road
    // node instead, and the retired one gave up its road nodes. The road node still has a row of its own - a V2
    // removal only marks it - so naming it is enough to ask for it.
    //
    //   north  (0,200)  o            the far end of what the neighbour collected
    //                   |  ws-100    merged, and now running all the way to the border
    //   middle (0,100)  x            the road node the neighbour's merge removed
    //                   |  ws-200    retired by that merge, road nodes given up
    //   border (0,50)   o
    [Fact]
    public async Task WithARoadNodeIdANeighboursMergeRemoved_ThenTheRoadNodeIsStillLoaded()
    {
        // Arrange
        var sp = await BuildServiceProvider();

        var store = sp.GetRequiredService<IDocumentStore>();

        const int northNodeId = 1;
        const int middleNodeId = 2;
        const int borderNodeId = 3;
        const int neighbourSegmentId = 100;
        const int takenOverSegmentId = 200;

        await using (var session = store.LightweightSession())
        {
            foreach (var (roadNodeId, y) in new[] { (northNodeId, 200), (middleNodeId, 100), (borderNodeId, 50) })
            {
                var roadNodeWasAdded = TestData.Fixture.Create<RoadRegistry.RoadNode.Events.V2.RoadNodeWasAdded>() with
                {
                    RoadNodeId = new RoadNodeId(roadNodeId),
                    Geometry = RoadNodeGeometry.Create(new Point(0, y) { SRID = WellknownSrids.Lambert08 })
                };
                session.Events.AppendOrStartStream(StreamKeyFactory.Create(typeof(RoadNode), roadNodeWasAdded.RoadNodeId), roadNodeWasAdded);
            }

            var neighbourSegment = TestData.Fixture.Create<RoadRegistry.RoadSegment.Events.V2.RoadSegmentWasAdded>() with
            {
                RoadSegmentId = new RoadSegmentId(neighbourSegmentId),
                Geometry = BuildRoadSegmentGeometry(0, 200, 0, 100),
                StartNodeId = new RoadNodeId(northNodeId),
                EndNodeId = new RoadNodeId(middleNodeId)
            };
            var takenOverSegment = TestData.Fixture.Create<RoadRegistry.RoadSegment.Events.V2.RoadSegmentWasAdded>() with
            {
                RoadSegmentId = new RoadSegmentId(takenOverSegmentId),
                Geometry = BuildRoadSegmentGeometry(0, 100, 0, 50),
                StartNodeId = new RoadNodeId(middleNodeId),
                EndNodeId = new RoadNodeId(borderNodeId)
            };

            session.Events.AppendOrStartStream(StreamKeyFactory.Create(typeof(RoadSegment), neighbourSegment.RoadSegmentId), neighbourSegment);
            session.Events.AppendOrStartStream(StreamKeyFactory.Create(typeof(RoadSegment), takenOverSegment.RoadSegmentId), takenOverSegment);

            await session.SaveChangesAsync();
        }

        // What the neighbour's upload left behind.
        await using (var session = store.LightweightSession())
        {
            var merged = TestData.Fixture.Create<RoadRegistry.RoadSegment.Events.V2.RoadSegmentWasMerged>() with
            {
                RoadSegmentId = new RoadSegmentId(neighbourSegmentId),
                OtherRoadSegmentId = new RoadSegmentId(takenOverSegmentId),
                Geometry = BuildRoadSegmentGeometry(0, 200, 0, 50),
                StartNodeId = new RoadNodeId(northNodeId),
                EndNodeId = new RoadNodeId(borderNodeId)
            };
            var retired = TestData.Fixture.Create<RoadRegistry.RoadSegment.Events.V2.RoadSegmentWasRetiredBecauseOfMerger>() with
            {
                RoadSegmentId = new RoadSegmentId(takenOverSegmentId),
                MergedRoadSegmentId = new RoadSegmentId(neighbourSegmentId)
            };
            var roadNodeWasRemoved = TestData.Fixture.Create<RoadRegistry.RoadNode.Events.V2.RoadNodeWasRemoved>() with
            {
                RoadNodeId = new RoadNodeId(middleNodeId)
            };

            session.Events.AppendOrStartStream(StreamKeyFactory.Create(typeof(RoadSegment), merged.RoadSegmentId), merged);
            session.Events.AppendOrStartStream(StreamKeyFactory.Create(typeof(RoadSegment), retired.RoadSegmentId), retired);
            session.Events.AppendOrStartStream(StreamKeyFactory.Create(typeof(RoadNode), roadNodeWasRemoved.RoadNodeId), roadNodeWasRemoved);

            await session.SaveChangesAsync();
        }

        // What the second upload names: the road node its neighbour merged away.
        var requestIds = new RoadNetworkIds([new(middleNodeId)], [], [], []);

        // Act
        var ids = await LoadUnderlyingIds(sp, ids: requestIds);

        // Assert
        ids.RoadNodeIds.Should().Contain(new RoadNodeId(middleNodeId),
            "a road node named by the upload has to be loaded so the migration can tell it was removed rather than report it missing");
    }

    [Fact]
    public async Task WithRoadNodeIds_ThenResult()
    {
        // Arrange
        var sp = await BuildServiceProvider();

        var store = sp.GetRequiredService<IDocumentStore>();

        await using (var session = store.LightweightSession())
        {
            var roadSegment1 = TestData.Fixture.Create<RoadRegistry.RoadSegment.Events.V2.RoadSegmentWasAdded>() with
            {
                RoadSegmentId = new RoadSegmentId(1),
                Geometry = BuildRoadSegmentGeometry(0, 0, 10, 0),
                StartNodeId = new RoadNodeId(1),
                EndNodeId = new RoadNodeId(2)
            };
            var roadSegment2 = TestData.Fixture.Create<RoadRegistry.RoadSegment.Events.V2.RoadSegmentWasAdded>() with
            {
                RoadSegmentId = new RoadSegmentId(2),
                Geometry = BuildRoadSegmentGeometry(0, 100, 10, 100)
            };
            var gradeSeparatedJunction = TestData.Fixture.Create<RoadRegistry.GradeSeparatedJunction.Events.V2.GradeSeparatedJunctionWasAdded>() with
            {
                GradeSeparatedJunctionId = new GradeSeparatedJunctionId(1),
                LowerRoadSegmentId = roadSegment1.RoadSegmentId
            };
            var gradeJunction = TestData.Fixture.Create<RoadRegistry.GradeJunction.Events.V2.GradeJunctionWasAdded>() with
            {
                GradeJunctionId = new GradeJunctionId(1),
                RoadSegmentId1 = roadSegment1.RoadSegmentId
            };

            session.Events.AppendOrStartStream(StreamKeyFactory.Create(typeof(RoadSegment), roadSegment1.RoadSegmentId), roadSegment1);
            session.Events.AppendOrStartStream(StreamKeyFactory.Create(typeof(RoadSegment), roadSegment2.RoadSegmentId), roadSegment2);
            session.Events.AppendOrStartStream(StreamKeyFactory.Create(typeof(GradeSeparatedJunction), gradeSeparatedJunction.GradeSeparatedJunctionId), gradeSeparatedJunction);
            session.Events.AppendOrStartStream(StreamKeyFactory.Create(typeof(GradeJunction), gradeJunction.GradeJunctionId), gradeJunction);

            AppendRoadNodes(session, 1, 2);

            await session.SaveChangesAsync();
        }

        var requestIds = new RoadNetworkIds(
            [new(1)],
            [],
            []
            ,[]);

        // Act
        var ids = await LoadUnderlyingIds(sp, ids: requestIds);

        // Assert
        var expectedIds = new RoadNetworkIds(
            [new(1), new(2)],
            [new(1)],
            [new(1)],
            [new(1)]);
        ids.Should().BeEquivalentTo(expectedIds);
    }

    [Fact]
    public async Task WithRoadSegmentIds_ThenResult()
    {
        // Arrange
        var sp = await BuildServiceProvider();

        var store = sp.GetRequiredService<IDocumentStore>();

        await using (var session = store.LightweightSession())
        {
            var roadSegment1 = TestData.Fixture.Create<RoadRegistry.RoadSegment.Events.V2.RoadSegmentWasAdded>() with
            {
                RoadSegmentId = new RoadSegmentId(1),
                Geometry = BuildRoadSegmentGeometry(0, 0, 10, 0),
                StartNodeId = new RoadNodeId(1),
                EndNodeId = new RoadNodeId(2)
            };
            var roadSegment2 = TestData.Fixture.Create<RoadRegistry.RoadSegment.Events.V2.RoadSegmentWasAdded>() with
            {
                RoadSegmentId = new RoadSegmentId(2),
                Geometry = BuildRoadSegmentGeometry(0, 100, 10, 100)
            };
            var gradeSeparatedJunction = TestData.Fixture.Create<RoadRegistry.GradeSeparatedJunction.Events.V2.GradeSeparatedJunctionWasAdded>() with
            {
                GradeSeparatedJunctionId = new GradeSeparatedJunctionId(1),
                LowerRoadSegmentId = roadSegment1.RoadSegmentId
            };
            var gradeJunction = TestData.Fixture.Create<RoadRegistry.GradeJunction.Events.V2.GradeJunctionWasAdded>() with
            {
                GradeJunctionId = new GradeJunctionId(1),
                RoadSegmentId1 = roadSegment1.RoadSegmentId
            };

            session.Events.AppendOrStartStream(StreamKeyFactory.Create(typeof(RoadSegment), roadSegment1.RoadSegmentId), roadSegment1);
            session.Events.AppendOrStartStream(StreamKeyFactory.Create(typeof(RoadSegment), roadSegment2.RoadSegmentId), roadSegment2);
            session.Events.AppendOrStartStream(StreamKeyFactory.Create(typeof(GradeSeparatedJunction), gradeSeparatedJunction.GradeSeparatedJunctionId), gradeSeparatedJunction);
            session.Events.AppendOrStartStream(StreamKeyFactory.Create(typeof(GradeJunction), gradeJunction.GradeJunctionId), gradeJunction);

            AppendRoadNodes(session, 1, 2);

            await session.SaveChangesAsync();
        }

        var requestIds = new RoadNetworkIds(
            [],
            [new(1)],
            []
            ,[]);

        // Act
        var ids = await LoadUnderlyingIds(sp, ids: requestIds);

        // Assert
        var expectedIds = new RoadNetworkIds(
            [new(1), new(2)],
            [new(1)],
            [new(1)],
            [new(1)]);
        ids.Should().BeEquivalentTo(expectedIds);
    }

    [Fact]
    public async Task WithGradeSeparatedJunctionIds_ThenResult()
    {
        // Arrange
        var sp = await BuildServiceProvider();

        var store = sp.GetRequiredService<IDocumentStore>();

        await using (var session = store.LightweightSession())
        {
            var roadSegment1 = TestData.Fixture.Create<RoadRegistry.RoadSegment.Events.V2.RoadSegmentWasAdded>() with
            {
                RoadSegmentId = new RoadSegmentId(1),
                Geometry = BuildRoadSegmentGeometry(0, 0, 10, 0),
                StartNodeId = new RoadNodeId(1),
                EndNodeId = new RoadNodeId(2)
            };
            var roadSegment2 = TestData.Fixture.Create<RoadRegistry.RoadSegment.Events.V2.RoadSegmentWasAdded>() with
            {
                RoadSegmentId = new RoadSegmentId(2),
                Geometry = BuildRoadSegmentGeometry(0, 100, 10, 100)
            };
            var gradeSeparatedJunction = TestData.Fixture.Create<RoadRegistry.GradeSeparatedJunction.Events.V2.GradeSeparatedJunctionWasAdded>() with
            {
                GradeSeparatedJunctionId = new GradeSeparatedJunctionId(1),
                LowerRoadSegmentId = roadSegment1.RoadSegmentId
            };
            var gradeJunction = TestData.Fixture.Create<RoadRegistry.GradeJunction.Events.V2.GradeJunctionWasAdded>() with
            {
                GradeJunctionId = new GradeJunctionId(1),
                RoadSegmentId1 = roadSegment1.RoadSegmentId
            };

            session.Events.AppendOrStartStream(StreamKeyFactory.Create(typeof(RoadSegment), roadSegment1.RoadSegmentId), roadSegment1);
            session.Events.AppendOrStartStream(StreamKeyFactory.Create(typeof(RoadSegment), roadSegment2.RoadSegmentId), roadSegment2);
            session.Events.AppendOrStartStream(StreamKeyFactory.Create(typeof(GradeSeparatedJunction), gradeSeparatedJunction.GradeSeparatedJunctionId), gradeSeparatedJunction);
            session.Events.AppendOrStartStream(StreamKeyFactory.Create(typeof(GradeJunction), gradeJunction.GradeJunctionId), gradeJunction);

            AppendRoadNodes(session, 1, 2);

            await session.SaveChangesAsync();
        }

        var requestIds = new RoadNetworkIds(
            [],
            [],
            [new(1)]
            ,[]);

        // Act
        var ids = await LoadUnderlyingIds(sp, ids: requestIds);

        // Assert
        var expectedIds = new RoadNetworkIds(
            [new(1), new(2)],
            [new(1)],
            [new(1)],
            [new(1)]);
        ids.Should().BeEquivalentTo(expectedIds);
    }

    [Fact]
    public async Task WithGradeJunctionIds_ThenResult()
    {
        // Arrange
        var sp = await BuildServiceProvider();

        var store = sp.GetRequiredService<IDocumentStore>();

        await using (var session = store.LightweightSession())
        {
            var roadSegment1 = TestData.Fixture.Create<RoadRegistry.RoadSegment.Events.V2.RoadSegmentWasAdded>() with
            {
                RoadSegmentId = new RoadSegmentId(1),
                Geometry = BuildRoadSegmentGeometry(0, 0, 10, 0),
                StartNodeId = new RoadNodeId(1),
                EndNodeId = new RoadNodeId(2)
            };
            var roadSegment2 = TestData.Fixture.Create<RoadRegistry.RoadSegment.Events.V2.RoadSegmentWasAdded>() with
            {
                RoadSegmentId = new RoadSegmentId(2),
                Geometry = BuildRoadSegmentGeometry(0, 100, 10, 100)
            };
            var gradeSeparatedJunction = TestData.Fixture.Create<RoadRegistry.GradeSeparatedJunction.Events.V2.GradeSeparatedJunctionWasAdded>() with
            {
                GradeSeparatedJunctionId = new GradeSeparatedJunctionId(1),
                LowerRoadSegmentId = roadSegment1.RoadSegmentId
            };
            var gradeJunction = TestData.Fixture.Create<RoadRegistry.GradeJunction.Events.V2.GradeJunctionWasAdded>() with
            {
                GradeJunctionId = new GradeJunctionId(1),
                RoadSegmentId1 = roadSegment1.RoadSegmentId
            };

            session.Events.AppendOrStartStream(StreamKeyFactory.Create(typeof(RoadSegment), roadSegment1.RoadSegmentId), roadSegment1);
            session.Events.AppendOrStartStream(StreamKeyFactory.Create(typeof(RoadSegment), roadSegment2.RoadSegmentId), roadSegment2);
            session.Events.AppendOrStartStream(StreamKeyFactory.Create(typeof(GradeSeparatedJunction), gradeSeparatedJunction.GradeSeparatedJunctionId), gradeSeparatedJunction);
            session.Events.AppendOrStartStream(StreamKeyFactory.Create(typeof(GradeJunction), gradeJunction.GradeJunctionId), gradeJunction);

            AppendRoadNodes(session, 1, 2);

            await session.SaveChangesAsync();
        }

        var requestIds = new RoadNetworkIds(
            [],
            [],
            [],
            [new(1)]);

        // Act
        var ids = await LoadUnderlyingIds(sp, ids: requestIds);

        // Assert
        var expectedIds = new RoadNetworkIds(
            [new(1), new(2)],
            [new(1)],
            [new(1)],
            [new(1)]);
        ids.Should().BeEquivalentTo(expectedIds);
    }

    [Fact]
    public async Task WithGeometryAndIds_ThenCombinedResult()
    {
        // Arrange
        var sp = await BuildServiceProvider();

        var store = sp.GetRequiredService<IDocumentStore>();

        await using var session = store.LightweightSession();

        var roadSegmentIntersecting = TestData.Fixture.Create<RoadRegistry.RoadSegment.Events.V2.RoadSegmentWasAdded>() with
        {
            RoadSegmentId = new RoadSegmentId(1),
            Geometry = BuildRoadSegmentGeometry(0, 0, 10, 0),
            StartNodeId = new RoadNodeId(1),
            EndNodeId = new RoadNodeId(2)
        };
        var roadSegmentNotIntersecting = TestData.Fixture.Create<RoadRegistry.RoadSegment.Events.V2.RoadSegmentWasAdded>() with
        {
            RoadSegmentId = new RoadSegmentId(2),
            Geometry = BuildRoadSegmentGeometry(0, 100, 10, 100),
            StartNodeId = new  RoadNodeId(3),
            EndNodeId = new RoadNodeId(4)
        };
        var gradeSeparatedJunctionIntersecting = TestData.Fixture.Create<RoadRegistry.GradeSeparatedJunction.Events.V2.GradeSeparatedJunctionWasAdded>() with
        {
            GradeSeparatedJunctionId = new GradeSeparatedJunctionId(1),
            LowerRoadSegmentId = roadSegmentIntersecting.RoadSegmentId
        };
        var gradeJunctionIntersecting = TestData.Fixture.Create<RoadRegistry.GradeJunction.Events.V2.GradeJunctionWasAdded>() with
        {
            GradeJunctionId = new GradeJunctionId(1),
            RoadSegmentId1 = roadSegmentIntersecting.RoadSegmentId
        };

        session.Events.AppendOrStartStream(StreamKeyFactory.Create(typeof(RoadSegment), roadSegmentIntersecting.RoadSegmentId), roadSegmentIntersecting);
        session.Events.AppendOrStartStream(StreamKeyFactory.Create(typeof(RoadSegment), roadSegmentNotIntersecting.RoadSegmentId), roadSegmentNotIntersecting);
        session.Events.AppendOrStartStream(StreamKeyFactory.Create(typeof(GradeSeparatedJunction), gradeSeparatedJunctionIntersecting.GradeSeparatedJunctionId), gradeSeparatedJunctionIntersecting);
        session.Events.AppendOrStartStream(StreamKeyFactory.Create(typeof(GradeJunction), gradeJunctionIntersecting.GradeJunctionId), gradeJunctionIntersecting);

        AppendRoadNodes(session, 1, 2, 3, 4);

        await session.SaveChangesAsync();

        var requestGeometry = BuildRoadSegmentGeometry(5, -5, 5, 5).Value;
        var requestIds = new RoadNetworkIds(
            [],
            [roadSegmentNotIntersecting.RoadSegmentId],
            [],
            []);

        // Act
        var ids = await LoadUnderlyingIds(sp, requestGeometry, requestIds);

        // Assert
        var expectedIds = new RoadNetworkIds(
            [new(1), new(2), new(3), new(4)],
            [new(1), new(2)],
            [new(1)],
            [new(1)]);
        ids.Should().BeEquivalentTo(expectedIds);
    }

    // A removal only marks the aggregate document. The removed entities are still handed to the action, which can then
    // say for itself that they are removed; only an extract leaves them out.
    [Fact]
    public async Task GivenRemovedRoadSegmentAndJunctions_ThenRetrieved()
    {
        // Arrange
        var sp = await BuildServiceProvider();

        var store = sp.GetRequiredService<IDocumentStore>();

        var roadSegment = TestData.Fixture.Create<RoadRegistry.RoadSegment.Events.V2.RoadSegmentWasAdded>() with
        {
            RoadSegmentId = new RoadSegmentId(1),
            Geometry = BuildRoadSegmentGeometry(0, 0, 10, 0),
            StartNodeId = new RoadNodeId(1),
            EndNodeId = new RoadNodeId(2)
        };
        var removedRoadSegment = TestData.Fixture.Create<RoadRegistry.RoadSegment.Events.V2.RoadSegmentWasAdded>() with
        {
            RoadSegmentId = new RoadSegmentId(2),
            Geometry = BuildRoadSegmentGeometry(0, 1, 10, 1),
            StartNodeId = new RoadNodeId(3),
            EndNodeId = new RoadNodeId(4)
        };
        var removedGradeSeparatedJunction = TestData.Fixture.Create<RoadRegistry.GradeSeparatedJunction.Events.V2.GradeSeparatedJunctionWasAdded>() with
        {
            GradeSeparatedJunctionId = new GradeSeparatedJunctionId(1),
            LowerRoadSegmentId = roadSegment.RoadSegmentId,
            UpperRoadSegmentId = removedRoadSegment.RoadSegmentId
        };
        var removedGradeJunction = TestData.Fixture.Create<RoadRegistry.GradeJunction.Events.V2.GradeJunctionWasAdded>() with
        {
            GradeJunctionId = new GradeJunctionId(1),
            RoadSegmentId1 = roadSegment.RoadSegmentId,
            RoadSegmentId2 = removedRoadSegment.RoadSegmentId
        };

        await using (var session = store.LightweightSession())
        {
            session.Events.AppendOrStartStream(StreamKeyFactory.Create(typeof(RoadSegment), roadSegment.RoadSegmentId), roadSegment);
            session.Events.AppendOrStartStream(StreamKeyFactory.Create(typeof(RoadSegment), removedRoadSegment.RoadSegmentId), removedRoadSegment);
            session.Events.AppendOrStartStream(StreamKeyFactory.Create(typeof(GradeSeparatedJunction), removedGradeSeparatedJunction.GradeSeparatedJunctionId), removedGradeSeparatedJunction);
            session.Events.AppendOrStartStream(StreamKeyFactory.Create(typeof(GradeJunction), removedGradeJunction.GradeJunctionId), removedGradeJunction);
            AppendRoadNodes(session, 1, 2, 3, 4);

            await session.SaveChangesAsync();
        }

        await using (var session = store.LightweightSession())
        {
            session.Events.AppendOrStartStream(StreamKeyFactory.Create(typeof(RoadSegment), removedRoadSegment.RoadSegmentId), TestData.Fixture.Create<RoadRegistry.RoadSegment.Events.V2.RoadSegmentWasRemoved>() with
            {
                RoadSegmentId = removedRoadSegment.RoadSegmentId
            });
            session.Events.AppendOrStartStream(StreamKeyFactory.Create(typeof(GradeSeparatedJunction), removedGradeSeparatedJunction.GradeSeparatedJunctionId), TestData.Fixture.Create<RoadRegistry.GradeSeparatedJunction.Events.V2.GradeSeparatedJunctionWasRemoved>() with
            {
                GradeSeparatedJunctionId = removedGradeSeparatedJunction.GradeSeparatedJunctionId
            });
            session.Events.AppendOrStartStream(StreamKeyFactory.Create(typeof(GradeJunction), removedGradeJunction.GradeJunctionId), TestData.Fixture.Create<RoadRegistry.GradeJunction.Events.V2.GradeJunctionWasRemoved>() with
            {
                GradeJunctionId = removedGradeJunction.GradeJunctionId
            });
            await session.SaveChangesAsync();
        }

        var requestGeometry = BuildRoadSegmentGeometry(5, -5, 5, 5).Value;
        var requestIds = new RoadNetworkIds(
            [new RoadNodeId(3)],
            [removedRoadSegment.RoadSegmentId],
            [removedGradeSeparatedJunction.GradeSeparatedJunctionId],
            [removedGradeJunction.GradeJunctionId]);

        // Act
        var ids = await LoadUnderlyingIds(sp, requestGeometry, requestIds);

        // Assert
        var expectedIds = new RoadNetworkIds(
            [new(1), new(2), new(3), new(4)],
            [new(1), new(2)],
            [new(1)],
            [new(1)]);
        ids.Should().BeEquivalentTo(expectedIds);
    }

    // A road segment retired by a merger or a split is historized, not removed: it is still found, but it no longer
    // hangs off any road node.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GivenRoadSegmentRetiredBecauseOfMergerOrSplit_ThenRetrievedWithoutRoadNodes(bool retiredBecauseOfSplit)
    {
        // Arrange
        var sp = await BuildServiceProvider();

        var store = sp.GetRequiredService<IDocumentStore>();

        var roadSegment = TestData.Fixture.Create<RoadRegistry.RoadSegment.Events.V2.RoadSegmentWasAdded>() with
        {
            RoadSegmentId = new RoadSegmentId(1),
            Geometry = BuildRoadSegmentGeometry(0, 0, 10, 0),
            StartNodeId = new RoadNodeId(1),
            EndNodeId = new RoadNodeId(2)
        };

        await using (var session = store.LightweightSession())
        {
            session.Events.AppendOrStartStream(StreamKeyFactory.Create(typeof(RoadSegment), roadSegment.RoadSegmentId), roadSegment);
            await session.SaveChangesAsync();
        }

        await using (var session = store.LightweightSession())
        {
            object retired = retiredBecauseOfSplit
                ? TestData.Fixture.Create<RoadRegistry.RoadSegment.Events.V2.RoadSegmentWasRetiredBecauseOfSplit>() with
                {
                    RoadSegmentId = roadSegment.RoadSegmentId
                }
                : TestData.Fixture.Create<RoadRegistry.RoadSegment.Events.V2.RoadSegmentWasRetiredBecauseOfMerger>() with
                {
                    RoadSegmentId = roadSegment.RoadSegmentId,
                    MergedRoadSegmentId = new RoadSegmentId(3)
                };
            session.Events.AppendOrStartStream(StreamKeyFactory.Create(typeof(RoadSegment), roadSegment.RoadSegmentId), retired);
            await session.SaveChangesAsync();
        }

        var requestGeometry = BuildRoadSegmentGeometry(5, -5, 5, 5).Value;

        // Act
        var ids = await LoadUnderlyingIds(sp, requestGeometry);

        // Assert
        var expectedIds = new RoadNetworkIds(
            [],
            [new(1)],
            [],
            []);
        ids.Should().BeEquivalentTo(expectedIds);
    }

    // An inwinning that removes a road crossing its border leaves the road node across the border out of the upload,
    // so nothing names that road node. What becomes of it depends on the roads of the neighbouring municipality that
    // still run to it, and those are nowhere near anything else the upload brings.
    [Fact]
    public async Task WithRemovedRoadSegmentIds_ThenTheRoadSegmentsAtItsRoadNodesComeAlong()
    {
        // Arrange
        var sp = await BuildServiceProvider();

        var store = sp.GetRequiredService<IDocumentStore>();

        await using (var session = store.LightweightSession())
        {
            var removed = TestData.Fixture.Create<RoadRegistry.RoadSegment.Events.V2.RoadSegmentWasAdded>() with
            {
                RoadSegmentId = new RoadSegmentId(1),
                Geometry = BuildRoadSegmentGeometry(0, 0, 10, 0),
                StartNodeId = new RoadNodeId(1),
                EndNodeId = new RoadNodeId(2)
            };
            var startingAtItsEndNode = TestData.Fixture.Create<RoadRegistry.RoadSegment.Events.V2.RoadSegmentWasAdded>() with
            {
                RoadSegmentId = new RoadSegmentId(2),
                Geometry = BuildRoadSegmentGeometry(10, 0, 20, 0),
                StartNodeId = new RoadNodeId(2),
                EndNodeId = new RoadNodeId(3)
            };
            var endingAtItsEndNode = TestData.Fixture.Create<RoadRegistry.RoadSegment.Events.V2.RoadSegmentWasAdded>() with
            {
                RoadSegmentId = new RoadSegmentId(3),
                Geometry = BuildRoadSegmentGeometry(10, 10, 10, 0),
                StartNodeId = new RoadNodeId(4),
                EndNodeId = new RoadNodeId(2)
            };
            var endingAtItsStartNode = TestData.Fixture.Create<RoadRegistry.RoadSegment.Events.V2.RoadSegmentWasAdded>() with
            {
                RoadSegmentId = new RoadSegmentId(4),
                Geometry = BuildRoadSegmentGeometry(-10, 0, 0, 0),
                StartNodeId = new RoadNodeId(5),
                EndNodeId = new RoadNodeId(1)
            };
            // One road further: it meets a road that comes along, not the road that is removed.
            var notMeetingTheRemovedRoad = TestData.Fixture.Create<RoadRegistry.RoadSegment.Events.V2.RoadSegmentWasAdded>() with
            {
                RoadSegmentId = new RoadSegmentId(5),
                Geometry = BuildRoadSegmentGeometry(20, 0, 30, 0),
                StartNodeId = new RoadNodeId(3),
                EndNodeId = new RoadNodeId(6)
            };

            foreach (var roadSegment in new[] { removed, startingAtItsEndNode, endingAtItsEndNode, endingAtItsStartNode, notMeetingTheRemovedRoad })
            {
                session.Events.AppendOrStartStream(StreamKeyFactory.Create(typeof(RoadSegment), roadSegment.RoadSegmentId), roadSegment);
            }

            AppendRoadNodes(session, 1, 2, 3, 4, 5, 6);

            await session.SaveChangesAsync();
        }

        var requestIds = new RoadNetworkIds([], [new(1)], [], [])
        {
            RemovedRoadSegmentIds = [new(1)]
        };

        // Act
        var ids = await LoadUnderlyingIds(sp, ids: requestIds);

        // Assert
        ids.RoadSegmentIds.Should().BeEquivalentTo([new RoadSegmentId(1), new RoadSegmentId(2), new RoadSegmentId(3), new RoadSegmentId(4)]);
        ids.RoadNodeIds.Should().BeEquivalentTo([new RoadNodeId(1), new RoadNodeId(2), new RoadNodeId(3), new RoadNodeId(4), new RoadNodeId(5)]);
    }

    // A road segment that is only named, not named in order to be removed, brings nothing but itself: the road
    // segments it meets are not loaded for it.
    [Fact]
    public async Task WithRoadSegmentIdsThatAreNotRemoved_ThenTheRoadSegmentsAtItsRoadNodesDoNotComeAlong()
    {
        // Arrange
        var sp = await BuildServiceProvider();

        var store = sp.GetRequiredService<IDocumentStore>();

        await using (var session = store.LightweightSession())
        {
            var named = TestData.Fixture.Create<RoadRegistry.RoadSegment.Events.V2.RoadSegmentWasAdded>() with
            {
                RoadSegmentId = new RoadSegmentId(1),
                Geometry = BuildRoadSegmentGeometry(0, 0, 10, 0),
                StartNodeId = new RoadNodeId(1),
                EndNodeId = new RoadNodeId(2)
            };
            var meetingIt = TestData.Fixture.Create<RoadRegistry.RoadSegment.Events.V2.RoadSegmentWasAdded>() with
            {
                RoadSegmentId = new RoadSegmentId(2),
                Geometry = BuildRoadSegmentGeometry(10, 0, 20, 0),
                StartNodeId = new RoadNodeId(2),
                EndNodeId = new RoadNodeId(3)
            };

            session.Events.AppendOrStartStream(StreamKeyFactory.Create(typeof(RoadSegment), named.RoadSegmentId), named);
            session.Events.AppendOrStartStream(StreamKeyFactory.Create(typeof(RoadSegment), meetingIt.RoadSegmentId), meetingIt);

            AppendRoadNodes(session, 1, 2, 3);

            await session.SaveChangesAsync();
        }

        var requestIds = new RoadNetworkIds([], [new(1)], [], []);

        // Act
        var ids = await LoadUnderlyingIds(sp, ids: requestIds);

        // Assert
        ids.RoadSegmentIds.Should().BeEquivalentTo([new RoadSegmentId(1)]);
        ids.RoadNodeIds.Should().BeEquivalentTo([new RoadNodeId(1), new RoadNodeId(2)]);
    }

    // What the load takes, by id.
    private async Task<RoadNetworkIds> LoadUnderlyingIds(IServiceProvider sp, Geometry? geometry = null, RoadNetworkIds? ids = null)
    {
        var store = sp.GetRequiredService<IDocumentStore>();
        var repo = sp.GetRequiredService<IRoadNetworkRepository>();

        await using var session = store.LightweightSession();
        return IdsOf(await repo.LoadUnderlying(session, new ScopedRoadNetworkId(Guid.NewGuid()), geometry, ids));
    }
}
