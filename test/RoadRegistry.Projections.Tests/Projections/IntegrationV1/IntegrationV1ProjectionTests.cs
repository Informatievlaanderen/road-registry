namespace RoadRegistry.Projections.Tests.Projections.IntegrationV1;

using System;
using System.Linq;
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
        (await scenario.Query<RoadNodeVersionRecord>()).Select(x => x.Position).Should().BeEquivalentTo([1L, 3L]);
        (await scenario.Query<GradeSeparatedJunctionVersionRecord>()).Select(x => x.Position).Should().BeEquivalentTo([2L, 4L]);
    }

    // The position is the sequence number of the event, which the scenario counts from 1.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task EveryEventOfARoadNodeAddsAVersionAndTheInwinningClosesItsHistory(bool sameBatch)
    {
        var scenario = Scenario();
        object[] events =
        [
            ImportedNode(),
            ModifiedNode(),
            new RoadNodeWasMigrated { RoadNodeId = new RoadNodeId(1), Geometry = _testData.Segment1StartNodeAdded.Geometry, Grensknoop = false, Provenance = Later }
        ];

        if (sameBatch)
        {
            await scenario.GivenAsync(events);
        }
        else
        {
            foreach (var @event in events)
            {
                await scenario.GivenAsync(@event);
            }
        }

        var versions = await scenario.Query<RoadNodeVersionRecord>(q => q.OrderBy(x => x.Position));
        versions.Select(x => (x.Position, x.Id, x.Version, x.TypeId, x.IsMigrated, x.IsRemoved)).Should().Equal(
            (1, 1, 1, RoadNodeType.EndNode.Translation.Identifier, false, false),
            (2, 1, 2, RoadNodeType.FakeNode.Translation.Identifier, false, false),
            (3, 1, 2, RoadNodeType.FakeNode.Translation.Identifier, true, false));

        // The last one is the road node as V1 left it, at the moment it was ingewonnen.
        versions[2].Geometry.Should().Be(versions[1].Geometry);
        versions[2].Geometry.SRID.Should().Be(31370);
        versions[2].CreatedOnTimestamp.Should().Be(versions[0].CreatedOnTimestamp);
        versions[1].VersionTimestamp.Should().Be(Provenance.Timestamp.ToDateTimeOffset());
        versions[2].VersionTimestamp.Should().Be(Later.Timestamp.ToDateTimeOffset());

        (await scenario.Query<RoadNodeRecord>()).Should().BeEmpty();
    }

    [Fact]
    public async Task ARemovalAddsAVersionThatIsFlaggedAndWhatLeavesWithoutGoingToV2IsFlaggedBoth()
    {
        var scenario = Scenario();

        await scenario.GivenAsync(
            ImportedNode(),
            new RoadNodeRemoved { RoadNodeId = 1, Provenance = Provenance },
            new GradeSeparatedJunctionAdded { Id = 1, TemporaryId = 1, LowerRoadSegmentId = 10, UpperRoadSegmentId = 20, Type = GradeSeparatedJunctionType.Bridge, Geometry = null, Provenance = Provenance },
            ModifiedJunction());
        await scenario.GivenAsync(
            new RoadNodeWasRemovedBecauseOfMigration { RoadNodeId = new RoadNodeId(1), Geometry = _testData.Segment1StartNodeAdded.Geometry, Provenance = Later },
            new GradeSeparatedJunctionWasChangedToGradeJunction { GradeSeparatedJunctionId = new GradeSeparatedJunctionId(1), GradeJunctionId = new GradeJunctionId(1), Provenance = Later });

        (await scenario.Query<RoadNodeVersionRecord>(q => q.OrderBy(x => x.Position)))
            .Select(x => (x.Position, x.IsRemoved, x.IsMigrated))
            .Should().Equal((1, false, false), (2, true, false), (5, true, true));

        var junctions = await scenario.Query<GradeSeparatedJunctionVersionRecord>(q => q.OrderBy(x => x.Position));
        junctions.Select(x => (x.Position, x.UpperRoadSegmentId, x.TypeId, x.IsRemoved, x.IsMigrated)).Should().Equal(
            (3, 20, GradeSeparatedJunctionType.Bridge.Translation.Identifier, false, false),
            (4, 30, GradeSeparatedJunctionType.Tunnel.Translation.Identifier, false, false),
            (6, 30, GradeSeparatedJunctionType.Tunnel.Translation.Identifier, true, true));
        junctions[2].VersionTimestamp.Should().Be(Later.Timestamp.ToDateTimeOffset());
    }

    // No row is changed, so there is nothing to keep a version of.
    [Fact]
    public async Task WhatIsSkippedAddsNoVersion()
    {
        var scenario = Scenario();

        await scenario.GivenAsync(
            new RoadNodeRemoved { RoadNodeId = 1, Provenance = Provenance },
            new GradeSeparatedJunctionRemoved { Id = 1, Provenance = Provenance },
            new RoadNodeWasMigrated { RoadNodeId = new RoadNodeId(1), Geometry = _testData.Segment1StartNodeAdded.Geometry, Grensknoop = false, Provenance = Provenance },
            new GradeSeparatedJunctionWasRemovedBecauseOfMigration { GradeSeparatedJunctionId = new GradeSeparatedJunctionId(1), Provenance = Provenance });

        (await scenario.Query<RoadNodeVersionRecord>()).Should().BeEmpty();
        (await scenario.Query<GradeSeparatedJunctionVersionRecord>()).Should().BeEmpty();
    }

    private ProvenanceData Later => new(new Provenance(
        _testData.Provenance.Timestamp.Plus(NodaTime.Duration.FromDays(1)),
        _testData.Provenance.Application,
        _testData.Provenance.Reason,
        _testData.Provenance.Operator,
        _testData.Provenance.Modification,
        _testData.Provenance.Organisation));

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
