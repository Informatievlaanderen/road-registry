namespace RoadRegistry.Projections.Tests.Projections.IntegrationV2;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using JasperFx.Events;
using Microsoft.Extensions.Logging;
using NetTopologySuite.Geometries;
using NodaTime;
using RoadRegistry.Infrastructure.MartenDb.Projections;
using RoadRegistry.IntegrationV2.Projections;
using RoadRegistry.IntegrationV2.Schema;
using RoadRegistry.IntegrationV2.Schema.Records;
using RoadRegistry.ValueObjects;

// The rows are written straight into the read model, the way the handlers of the other sub-projections leave them in the
// change tracker, so that every test can draw the roads it is about.
public class UnjustifiedObjectsIntegrationV2ProjectionTests
{
    private const int Heen = 1;
    private const int Beide = 3;
    private const int Geen = 4;
    private const int NietGekend = -8;

    private static readonly GeometryFactory Factory = new(new PrecisionModel(), 3812);
    private static readonly Instant Now = Instant.FromUtc(2026, 12, 24, 10, 0);
    private static readonly int Gerealiseerd = RoadSegmentStatusV2.Gerealiseerd.Translation.Identifier;
    private static readonly int Gehistoreerd = RoadSegmentStatusV2.Gehistoreerd.Translation.Identifier;
    private static readonly int Validatieknoop = RoadNodeTypeV2.Validatieknoop.Translation.Identifier;
    private static readonly int EchteKnoop = RoadNodeTypeV2.EchteKnoop.Translation.Identifier;

    private static IntegrationV2ProjectionScenario Scenario() => new(new ApplyChanges(), new UnjustifiedObjectsIntegrationV2Projection());

    // 1 --A-- 2 --B-- 3, one straight road with a validatieknoop in the middle.
    private static Change[] StraightRoadWithValidatieknoop(bool grensknoop = false) =>
    [
        Node(1, 0, 0, EchteKnoop),
        Node(2, 10, 0, Validatieknoop, grensknoop),
        Node(3, 20, 0, EchteKnoop),
        Segment(1, 1, 2, [(0, 0), (10, 0)]),
        Segment(2, 2, 3, [(10, 0), (20, 0)])
    ];

    [Fact]
    public async Task AValidatieknoopBetweenTwoRoadSegmentsThatCouldBeOneIsUnjustified()
    {
        var scenario = Scenario();

        await scenario.GivenAsync(StraightRoadWithValidatieknoop());

        var unjustified = (await scenario.Query<UnjustifiedValidationRoadNodeRecord>()).Should().ContainSingle().Subject;
        unjustified.RoadNodeId.Should().Be(2);
        unjustified.RoadSegmentId1.Should().Be(1);
        unjustified.RoadSegmentId2.Should().Be(2);
    }

    [Fact]
    public async Task TheDirectionTheRoadSegmentsAreDrawnInDoesNotMatter()
    {
        var scenario = Scenario();

        await scenario.GivenAsync(
            Node(1, 0, 0, EchteKnoop),
            Node(2, 10, 0, Validatieknoop),
            Node(3, 20, 0, EchteKnoop),
            Segment(1, 2, 1, [(10, 0), (0, 0)]),
            Segment(2, 3, 2, [(20, 0), (10, 0)]));

        (await scenario.Query<UnjustifiedValidationRoadNodeRecord>()).Should().ContainSingle();
    }

    [Fact]
    public async Task AGrensknoopIsJustified()
    {
        var scenario = Scenario();

        await scenario.GivenAsync(StraightRoadWithValidatieknoop(grensknoop: true));

        (await scenario.Query<UnjustifiedValidationRoadNodeRecord>()).Should().BeEmpty();
    }

    [Fact]
    public async Task ARoadThatWouldStartAndEndInTheSameRoadNodeIsJustified()
    {
        var scenario = Scenario();

        await scenario.GivenAsync(
            Node(1, 0, 0, EchteKnoop),
            Node(2, 10, 0, Validatieknoop),
            Segment(1, 1, 2, [(0, 0), (10, 0)]),
            Segment(2, 2, 1, [(10, 0), (5, 5), (0, 0)]));

        (await scenario.Query<UnjustifiedValidationRoadNodeRecord>()).Should().BeEmpty();
    }

    [Fact]
    public async Task ARoadThatWouldCrossItselfIsJustified()
    {
        var scenario = Scenario();

        await scenario.GivenAsync(
            Node(1, 0, 0, EchteKnoop),
            Node(2, 10, 0, Validatieknoop),
            Node(3, 5, -5, EchteKnoop),
            Segment(1, 1, 2, [(0, 0), (10, 0)]),
            Segment(2, 2, 3, [(10, 0), (10, 5), (5, 5), (5, -5)]));

        (await scenario.Query<UnjustifiedValidationRoadNodeRecord>()).Should().BeEmpty();
    }

    // The answer depends on a road that is not one of the two: it follows that road when it comes, goes or stops being
    // gerealiseerd.
    [Fact]
    public async Task ARoadThatWouldCrossAnotherRoadTwiceIsJustifiedForAsLongAsThatRoadIsThere()
    {
        var scenario = Scenario();
        (double, double)[] crossingBoth = [(5, -5), (5, 5), (15, 5), (15, -5)];

        await scenario.GivenAsync(StraightRoadWithValidatieknoop());
        (await scenario.Query<UnjustifiedValidationRoadNodeRecord>()).Should().ContainSingle();

        await scenario.GivenAsync(Segment(3, null, null, crossingBoth));
        (await scenario.Query<UnjustifiedValidationRoadNodeRecord>()).Should().BeEmpty();

        await scenario.GivenAsync(Update<RoadSegmentRecord>(3, x => x.StatusId = Gehistoreerd));
        (await scenario.Query<UnjustifiedValidationRoadNodeRecord>()).Should().ContainSingle();

        await scenario.GivenAsync(Update<RoadSegmentRecord>(3, x => x.StatusId = Gerealiseerd));
        (await scenario.Query<UnjustifiedValidationRoadNodeRecord>()).Should().BeEmpty();

        await scenario.GivenAsync(Update<RoadSegmentRecord>(3, x => x.IsRemoved = true));
        (await scenario.Query<UnjustifiedValidationRoadNodeRecord>()).Should().ContainSingle();

        // Moved away from the one, it only crosses the other.
        await scenario.GivenAsync(Update<RoadSegmentRecord>(3, x =>
        {
            x.IsRemoved = false;
            x.SetGeometry(Line((5, -5), (5, 5)));
        }));
        (await scenario.Query<UnjustifiedValidationRoadNodeRecord>()).Should().ContainSingle();

        await scenario.GivenAsync(Update<RoadSegmentRecord>(3, x => x.SetGeometry(Line(crossingBoth))));
        (await scenario.Query<UnjustifiedValidationRoadNodeRecord>()).Should().BeEmpty();
    }

    [Fact]
    public async Task ARoadThatCrossesOnlyOnceDoesNotJustifyTheValidatieknoop()
    {
        var scenario = Scenario();

        await scenario.GivenAsync(StraightRoadWithValidatieknoop());
        await scenario.GivenAsync(Segment(3, null, null, [(5, -5), (5, 5)]));

        (await scenario.Query<UnjustifiedValidationRoadNodeRecord>()).Should().ContainSingle();
    }

    [Fact]
    public async Task TheRowGoesWhenTheRoadNodeIsNoLongerAValidatieknoopBetweenTwoRoadSegments()
    {
        var scenario = Scenario();

        await scenario.GivenAsync(StraightRoadWithValidatieknoop());

        // A third road segment arrives; the type follows in a later batch.
        await scenario.GivenAsync(Node(4, 10, 10, EchteKnoop), Segment(3, 2, 4, [(10, 0), (10, 10)]));
        (await scenario.Query<UnjustifiedValidationRoadNodeRecord>()).Should().BeEmpty();

        await scenario.GivenAsync(Update<RoadNodeRecord>(2, x => x.TypeId = EchteKnoop));
        (await scenario.Query<UnjustifiedValidationRoadNodeRecord>()).Should().BeEmpty();

        // And leaves again.
        await scenario.GivenAsync(Update<RoadSegmentRecord>(3, x => x.IsRemoved = true), Update<RoadNodeRecord>(2, x => x.TypeId = Validatieknoop));
        (await scenario.Query<UnjustifiedValidationRoadNodeRecord>()).Should().ContainSingle();

        await scenario.GivenAsync(Update<RoadNodeRecord>(2, x => x.Grensknoop = true));
        (await scenario.Query<UnjustifiedValidationRoadNodeRecord>()).Should().BeEmpty();

        await scenario.GivenAsync(Update<RoadNodeRecord>(2, x => x.Grensknoop = false));
        (await scenario.Query<UnjustifiedValidationRoadNodeRecord>()).Should().ContainSingle();

        await scenario.GivenAsync(Update<RoadNodeRecord>(2, x => x.IsRemoved = true));
        (await scenario.Query<UnjustifiedValidationRoadNodeRecord>()).Should().BeEmpty();
    }

    [Fact]
    public async Task TheRowFollowsTheRoadSegmentsTheRoadNodeLiesBetween()
    {
        var scenario = Scenario();

        await scenario.GivenAsync(StraightRoadWithValidatieknoop());

        // Road segment 2 is replaced by road segment 5 in one batch.
        await scenario.GivenAsync(
            Update<RoadSegmentRecord>(2, x => x.IsRemoved = true),
            Segment(5, 2, 3, [(10, 0), (20, 0)]));

        var unjustified = (await scenario.Query<UnjustifiedValidationRoadNodeRecord>()).Should().ContainSingle().Subject;
        unjustified.RoadSegmentId1.Should().Be(1);
        unjustified.RoadSegmentId2.Should().Be(5);
    }

    [Theory]
    [InlineData(Beide, Beide, Geen, Geen, Geen, Geen, true)]
    [InlineData(Heen, Beide, Geen, Geen, Geen, Geen, true)]
    [InlineData(Geen, Geen, Beide, Heen, Geen, Geen, true)]
    [InlineData(Geen, Geen, Geen, Geen, Beide, Beide, true)]
    [InlineData(Beide, Geen, Geen, Beide, Geen, Geen, false)]
    [InlineData(Beide, NietGekend, Geen, Geen, Geen, Geen, false)]
    [InlineData(NietGekend, NietGekend, NietGekend, NietGekend, NietGekend, NietGekend, false)]
    public async Task AGradeJunctionOfRoadSegmentsThatShareATypeOfTrafficIsUnjustified(int car1, int car2, int bike1, int bike2, int pedestrian1, int pedestrian2, bool expected)
    {
        var scenario = Scenario();

        await scenario.GivenAsync(
            Segment(1, null, null, [(0, 0), (10, 0)], car1, bike1, pedestrian1),
            Segment(2, null, null, [(5, -5), (5, 5)], car2, bike2, pedestrian2),
            GradeJunction(1, 1, 2, 5, 0));

        var unjustified = await scenario.Query<UnjustifiedGradeJunctionRecord>();
        if (expected)
        {
            var record = unjustified.Should().ContainSingle().Subject;
            record.GradeJunctionId.Should().Be(1);
            record.RoadSegmentId1.Should().Be(1);
            record.RoadSegmentId2.Should().Be(2);
        }
        else
        {
            unjustified.Should().BeEmpty();
        }
    }

    // What counts is the traffic where the road segments cross, not anywhere on them.
    [Fact]
    public async Task OnlyTheTrafficAtTheCrossingCounts()
    {
        var scenario = Scenario();

        await scenario.GivenAsync(
            Segment(1, null, null, [(0, 0), (10, 0)], x => x with
            {
                CarTrafficDirection = [Value(0, 2, Beide), Value(2, 10, Geen)]
            }),
            Segment(2, null, null, [(5, -5), (5, 5)], Beide, Geen, Geen),
            GradeJunction(1, 1, 2, 5, 0));

        (await scenario.Query<UnjustifiedGradeJunctionRecord>()).Should().BeEmpty();

        await scenario.GivenAsync(Update<RoadSegmentRecord>(1, x => x.Attributes = x.Attributes with
        {
            CarTrafficDirection = [Value(0, 2, Geen), Value(2, 10, Beide)]
        }));

        (await scenario.Query<UnjustifiedGradeJunctionRecord>()).Should().ContainSingle();
    }

    [Fact]
    public async Task TheRowOfAGradeJunctionFollowsTheRoadSegmentsAndTheJunction()
    {
        var scenario = Scenario();

        await scenario.GivenAsync(
            Segment(1, null, null, [(0, 0), (10, 0)], Beide, Geen, Geen),
            Segment(2, null, null, [(5, -5), (5, 5)], Beide, Geen, Geen),
            GradeJunction(1, 1, 2, 5, 0));
        (await scenario.Query<UnjustifiedGradeJunctionRecord>()).Should().ContainSingle();

        await scenario.GivenAsync(Update<RoadSegmentRecord>(2, x => x.Attributes = x.Attributes with { CarTrafficDirection = [Value(0, 10, Geen)] }));
        (await scenario.Query<UnjustifiedGradeJunctionRecord>()).Should().BeEmpty();

        await scenario.GivenAsync(Update<RoadSegmentRecord>(2, x => x.Attributes = x.Attributes with { CarTrafficDirection = [Value(0, 10, Heen)] }));
        (await scenario.Query<UnjustifiedGradeJunctionRecord>()).Should().ContainSingle();

        await scenario.GivenAsync(Update<RoadSegmentRecord>(2, x => x.IsRemoved = true));
        (await scenario.Query<UnjustifiedGradeJunctionRecord>()).Should().BeEmpty();

        await scenario.GivenAsync(Update<RoadSegmentRecord>(2, x => x.IsRemoved = false));
        (await scenario.Query<UnjustifiedGradeJunctionRecord>()).Should().ContainSingle();

        await scenario.GivenAsync(Update<GradeJunctionRecord>(1, x => x.IsRemoved = true));
        (await scenario.Query<UnjustifiedGradeJunctionRecord>()).Should().BeEmpty();
    }

    [Fact]
    public async Task ABatchThatChangesNothingThatMattersLeavesTheRowsAlone()
    {
        var scenario = Scenario();

        await scenario.GivenAsync(StraightRoadWithValidatieknoop());
        var before = (await scenario.Query<UnjustifiedValidationRoadNodeRecord>()).Single();

        await scenario.GivenAsync(Update<RoadSegmentRecord>(1, x => x.SetVersion(Now.Plus(Duration.FromDays(1)), "other")));

        (await scenario.Query<UnjustifiedValidationRoadNodeRecord>()).Single().DetectedOnTimestamp.Should().Be(before.DetectedOnTimestamp);
    }

    private static Change Node(int id, double x, double y, int typeId, bool grensknoop = false) => new(context =>
    {
        var record = new RoadNodeRecord { Id = id, TypeId = typeId, Grensknoop = grensknoop };
        record.SetGeometry(Factory.CreatePoint(new Coordinate(x, y)));
        record.SetCreatedOn(Now);
        record.SetVersion(Now, "test");
        context.RoadNodes.Add(record);
        return Task.CompletedTask;
    });

    private static Change Segment(int id, int? startNodeId, int? endNodeId, (double X, double Y)[] coordinates, int car = Beide, int bike = Beide, int pedestrian = Beide)
    {
        var length = Line(coordinates).Length;
        return Segment(id, startNodeId, endNodeId, coordinates, x => x with
        {
            CarTrafficDirection = [Value(0, length, car)],
            BikeTrafficDirection = [Value(0, length, bike)],
            PedestrianTrafficDirection = [Value(0, length, pedestrian)]
        });
    }

    private static Change Segment(int id, int? startNodeId, int? endNodeId, (double X, double Y)[] coordinates, Func<RoadSegmentAttributesRecord, RoadSegmentAttributesRecord> attributes) => new(context =>
    {
        var record = new RoadSegmentRecord
        {
            Id = id,
            StatusId = Gerealiseerd,
            StatusLabel = RoadSegmentStatusV2.Gerealiseerd.Translation.Name,
            StartNodeId = startNodeId,
            EndNodeId = endNodeId,
            Attributes = attributes(new RoadSegmentAttributesRecord())
        };
        record.SetGeometry(Line(coordinates));
        record.SetCreatedOn(Now);
        record.SetVersion(Now, "test");
        context.RoadSegments.Add(record);
        return Task.CompletedTask;
    });

    private static Change GradeJunction(int id, int roadSegmentId1, int roadSegmentId2, double x, double y) => new(context =>
    {
        var record = new GradeJunctionRecord
        {
            Id = id,
            RoadSegmentId1 = roadSegmentId1,
            RoadSegmentId2 = roadSegmentId2,
            Geometry = Factory.CreatePoint(new Coordinate(x, y))
        };
        record.SetCreatedOn(Now);
        record.SetVersion(Now, "test");
        context.GradeJunctions.Add(record);
        return Task.CompletedTask;
    });

    private static Change Update<T>(int id, Action<T> write)
        where T : class
        => new(async context => write((await context.Set<T>().FindAsync(id))!));

    private static RoadSegmentAttributeValue<int> Value(double from, double to, int value) => new() { FromPosition = from, ToPosition = to, Value = value };

    private static MultiLineString Line(params (double X, double Y)[] coordinates) =>
        Factory.CreateMultiLineString([Factory.CreateLineString(coordinates.Select(c => new Coordinate(c.X, c.Y)).ToArray())]);

    private sealed record Change(Func<IntegrationV2Context, Task> Apply);

    // Stands in for the handlers of the other sub-projections: changes tracked rows and leaves the saving to the driver.
    private sealed class ApplyChanges : IRoadNetworkChangesProjection<IntegrationV2Context>
    {
        public bool IsCatchingUp { get; set; }
        public ILogger? Logger { get; set; }

        public async Task Project(IntegrationV2Context session, IReadOnlyList<IEvent> events, CancellationToken cancellationToken)
        {
            foreach (var change in events.Select(x => x.Data).OfType<Change>())
            {
                await change.Apply(session);
            }
        }
    }
}
