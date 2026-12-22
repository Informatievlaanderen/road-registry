namespace RoadRegistry.Projections.Tests.Projections.IntegrationV1;

using System;
using System.Threading.Tasks;
using Be.Vlaanderen.Basisregisters.GrAr.Provenance;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using RoadRegistry.Extensions;
using RoadRegistry.GradeSeparatedJunction.Events.V1;
using RoadRegistry.GradeSeparatedJunction.Events.V2;
using RoadRegistry.IntegrationV1.Projections;
using RoadRegistry.IntegrationV1.Schema.Records;
using RoadRegistry.Projections.Tests.Projections.IntegrationV2;
using RoadRegistry.Projections.Tests.Projections.ReadProjections;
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

    [Fact]
    public async Task WhatIsUnknownCannotBeChangedButItsRemovalIsSkipped()
    {
        foreach (var @event in new object[] { ModifiedNode(), ModifiedJunction() })
        {
            var act = () => Scenario().GivenAsync(@event);

            await act.Should().ThrowAsync<InvalidOperationException>(@event.GetType().Name).WithMessage("*Record with id 1 is not found*");
        }

        var scenario = Scenario();
        await scenario.GivenAsync(
            new RoadNodeRemoved { RoadNodeId = 1, Provenance = Provenance },
            new GradeSeparatedJunctionRemoved { Id = 1, Provenance = Provenance });

        (await scenario.Query<RoadNodeRecord>()).Should().BeEmpty();
        (await scenario.Query<GradeSeparatedJunctionRecord>()).Should().BeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AV1ChangeToWhatIsIngewonnenIsSkippedAndLoggedAsAnError(bool sameBatch)
    {
        var logger = new CapturingLogger<IntegrationV1ProjectionTests>();
        var scenario = new IntegrationV1ProjectionScenario(
            new RoadNodeIntegrationV1Projection { Logger = logger },
            new GradeSeparatedJunctionIntegrationV1Projection { Logger = logger });
        object[] ingewonnen =
        [
            ImportedNode(),
            new GradeSeparatedJunctionAdded { Id = 1, TemporaryId = 1, LowerRoadSegmentId = 10, UpperRoadSegmentId = 20, Type = GradeSeparatedJunctionType.Bridge, Geometry = null, Provenance = Provenance },
            new RoadNodeWasMigrated { RoadNodeId = new RoadNodeId(1), Geometry = _testData.Segment1StartNodeAdded.Geometry, Grensknoop = false, Provenance = Provenance },
            new GradeSeparatedJunctionWasRemovedBecauseOfMigration { GradeSeparatedJunctionId = new GradeSeparatedJunctionId(1), Provenance = Provenance }
        ];
        object[] late = [ModifiedNode(), ModifiedJunction(), new RoadNodeRemoved { RoadNodeId = 1, Provenance = Provenance }];

        if (sameBatch)
        {
            await scenario.GivenAsync([.. ingewonnen, .. late]);
        }
        else
        {
            await scenario.GivenAsync(ingewonnen);
            await scenario.GivenAsync(late);
        }

        (await scenario.Query<RoadNodeRecord>()).Should().BeEmpty();
        (await scenario.Query<GradeSeparatedJunctionRecord>()).Should().BeEmpty();
        logger.Entries.Should().HaveCount(3).And.OnlyContain(x => x.Level == LogLevel.Error && x.Message.Contains("already ingewonnen"));
    }

    private RoadNodeModified ModifiedNode()
    {
        return new RoadNodeModified
        {
            RoadNodeId = 1,
            Geometry = _testData.Segment1EndNodeAdded.Geometry.EnsureLambert72(),
            Type = RoadNodeType.FakeNode,
            Version = 2,
            Provenance = Provenance
        };
    }

    private GradeSeparatedJunctionModified ModifiedJunction()
    {
        return new GradeSeparatedJunctionModified { Id = 1, LowerRoadSegmentId = 10, UpperRoadSegmentId = 30, Type = GradeSeparatedJunctionType.Tunnel, Provenance = Provenance };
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
