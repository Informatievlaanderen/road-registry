namespace RoadRegistry.Projections.Tests.Projections.IntegrationV1;

using System;
using System.Threading.Tasks;
using Be.Vlaanderen.Basisregisters.GrAr.Provenance;
using FluentAssertions;
using RoadRegistry.Extensions;
using RoadRegistry.GradeSeparatedJunction.Events.V1;
using RoadRegistry.GradeSeparatedJunction.Events.V2;
using RoadRegistry.IntegrationV1.Projections;
using RoadRegistry.IntegrationV1.Schema.Records;
using RoadRegistry.Projections.Tests.Projections.IntegrationV2;
using RoadRegistry.RoadNode.Events.V1;
using RoadRegistry.RoadNode.Events.V2;
using RoadRegistry.Tests.AggregateTests;
using RoadRegistry.ValueObjects;

public class IntegrationV1ProjectionTests
{
    private readonly RoadNetworkTestDataV2 _testData = new();

    private ProvenanceData Provenance => new(_testData.Provenance);

    private static IntegrationV1ProjectionScenario Scenario() => new(
        new RoadNodeIntegrationV1Projection(),
        new GradeSeparatedJunctionIntegrationV1Projection());

    [Fact]
    public void EnsureAllV1EventsAreHandledExactlyOnce()
    {
        IntegrationProjectionEventCoverage.AssertHandlesEverythingIn("RoadRegistry.RoadNode.Events.V1", new RoadNodeIntegrationV1Projection());
        IntegrationProjectionEventCoverage.AssertHandlesEverythingIn("RoadRegistry.GradeSeparatedJunction.Events.V1", new GradeSeparatedJunctionIntegrationV1Projection());
    }

    [Fact]
    public async Task ARoadNodeKeepsItsV1ValuesAndIsFlaggedWhenRemovedInV1()
    {
        var scenario = Scenario();

        await scenario.GivenAsync(ImportedNode());
        await scenario.GivenAsync(new RoadNodeModified
        {
            RoadNodeId = 1,
            Geometry = _testData.Segment1EndNodeAdded.Geometry.EnsureLambert72(),
            Type = RoadNodeType.FakeNode,
            Version = 2,
            Provenance = Provenance
        });

        var node = await scenario.Find<RoadNodeRecord>(1);
        node!.TypeId.Should().Be(RoadNodeType.FakeNode.Translation.Identifier);
        node.TypeLabel.Should().Be(RoadNodeType.FakeNode.Translation.Name);
        node.Version.Should().Be(2);
        node.Geometry.SRID.Should().Be(31370);
        node.BoundingBoxMaximumX.Should().Be(node.Geometry.EnvelopeInternal.MaxX);

        await scenario.GivenAsync(new RoadNodeRemoved { RoadNodeId = 1, Provenance = Provenance });

        (await scenario.Find<RoadNodeRecord>(1))!.IsRemoved.Should().BeTrue();
    }

    [Theory]
    [InlineData(typeof(RoadNodeWasMigrated), true)]
    [InlineData(typeof(RoadNodeWasMigrated), false)]
    [InlineData(typeof(RoadNodeWasRemovedBecauseOfMigration), false)]
    [InlineData(typeof(RoadNodeWasRemoved), false)]
    public async Task ARoadNodeThatIsIngewonnenOrRemovedByV2IsGone(Type eventType, bool sameBatch)
    {
        var scenario = Scenario();
        var id = new RoadNodeId(1);
        var geometry = _testData.Segment1StartNodeAdded.Geometry;

        object @event;
        if (eventType == typeof(RoadNodeWasMigrated))
        {
            @event = new RoadNodeWasMigrated { RoadNodeId = id, Geometry = geometry, Grensknoop = false, Provenance = Provenance };
        }
        else if (eventType == typeof(RoadNodeWasRemoved))
        {
            @event = new RoadNodeWasRemoved { RoadNodeId = id, Provenance = Provenance };
        }
        else
        {
            @event = new RoadNodeWasRemovedBecauseOfMigration { RoadNodeId = id, Geometry = geometry, Provenance = Provenance };
        }

        if (sameBatch)
        {
            await scenario.GivenAsync(ImportedNode(), @event);
        }
        else
        {
            await scenario.GivenAsync(ImportedNode());
            await scenario.GivenAsync(@event);
        }

        (await scenario.Query<RoadNodeRecord>()).Should().BeEmpty();
    }

    // That event alone does not put it in integration_road_v2, so without this it would be in neither.
    [Fact]
    public async Task ARoadNodeOfWhichOnlyTheTypeWasChangedByV2Stays()
    {
        var scenario = Scenario();

        await scenario.GivenAsync(ImportedNode());
        await scenario.GivenAsync(new RoadNodeTypeWasChanged { RoadNodeId = new RoadNodeId(1), Type = RoadNodeTypeV2.Validatieknoop, Provenance = Provenance });

        (await scenario.Find<RoadNodeRecord>(1))!.TypeId.Should().Be(RoadNodeType.EndNode.Translation.Identifier);
    }

    [Theory]
    [InlineData(typeof(GradeSeparatedJunctionWasMigrated))]
    [InlineData(typeof(GradeSeparatedJunctionWasRemovedBecauseOfMigration))]
    [InlineData(typeof(GradeSeparatedJunctionWasRemoved))]
    [InlineData(typeof(GradeSeparatedJunctionWasChangedToGradeJunction))]
    public async Task AGradeSeparatedJunctionKeepsItsV1ValuesUntilItIsIngewonnenOrRemovedByV2(Type eventType)
    {
        var scenario = Scenario();
        var id = new GradeSeparatedJunctionId(1);

        await scenario.GivenAsync(new ImportedGradeSeparatedJunction
        {
            Id = 1,
            LowerRoadSegmentId = 10,
            UpperRoadSegmentId = 20,
            Type = GradeSeparatedJunctionType.Bridge,
            Geometry = null,
            Origin = null!,
            When = default,
            Provenance = Provenance
        });

        var junction = await scenario.Find<GradeSeparatedJunctionRecord>(1);
        junction!.LowerRoadSegmentId.Should().Be(10);
        junction.UpperRoadSegmentId.Should().Be(20);
        junction.TypeId.Should().Be(GradeSeparatedJunctionType.Bridge.Translation.Identifier);
        junction.TypeLabel.Should().Be(GradeSeparatedJunctionType.Bridge.Translation.Name);

        var events = new object[]
        {
            new GradeSeparatedJunctionWasMigrated
            {
                GradeSeparatedJunctionId = id,
                LowerRoadSegmentId = new RoadSegmentId(10),
                UpperRoadSegmentId = new RoadSegmentId(20),
                Type = GradeSeparatedJunctionTypeV2.ByIdentifier[1],
                Provenance = Provenance
            },
            new GradeSeparatedJunctionWasRemovedBecauseOfMigration { GradeSeparatedJunctionId = id, Provenance = Provenance },
            new GradeSeparatedJunctionWasRemoved { GradeSeparatedJunctionId = id, Provenance = Provenance },
            new GradeSeparatedJunctionWasChangedToGradeJunction { GradeSeparatedJunctionId = id, GradeJunctionId = new GradeJunctionId(1), Provenance = Provenance }
        };
        await scenario.GivenAsync(Array.Find(events, x => x.GetType() == eventType)!);

        (await scenario.Query<GradeSeparatedJunctionRecord>()).Should().BeEmpty();
    }

    private ImportedRoadNode ImportedNode()
    {
        return new ImportedRoadNode
        {
            RoadNodeId = 1,
            Geometry = _testData.Segment1StartNodeAdded.Geometry.EnsureLambert72(),
            Type = RoadNodeType.EndNode,
            Version = 1,
            Origin = null!,
            When = default,
            Provenance = Provenance
        };
    }
}
