namespace RoadRegistry.Projections.Tests.Projections.IntegrationV2;

using System;
using System.Linq;
using System.Threading.Tasks;
using AutoFixture;
using Be.Vlaanderen.Basisregisters.GrAr.Provenance;
using FluentAssertions;
using RoadRegistry.GradeJunction.Events.V2;
using RoadRegistry.GradeSeparatedJunction.Events.V2;
using RoadRegistry.IntegrationV2.Projections;
using RoadRegistry.IntegrationV2.Schema.Records;
using RoadRegistry.Organization.Events.V2;
using RoadRegistry.RoadNode.Events.V2;
using RoadRegistry.Tests.AggregateTests;
using RoadRegistry.ValueObjects;

public class IntegrationV2ProjectionTests
{
    private readonly RoadNetworkTestDataV2 _testData = new();

    private ProvenanceData Provenance => new(_testData.Provenance);

    private static IntegrationV2ProjectionScenario Scenario() => new(
        new OrganizationIntegrationV2Projection(),
        new RoadNodeIntegrationV2Projection(),
        new GradeJunctionIntegrationV2Projection(),
        new GradeSeparatedJunctionIntegrationV2Projection());

    [Fact]
    public void EnsureAllEventsAreHandledExactlyOnce()
    {
        IntegrationProjectionEventCoverage.AssertHandlesEverythingIn("RoadRegistry.Organization.Events.V2", new OrganizationIntegrationV2Projection());
        IntegrationProjectionEventCoverage.AssertHandlesEverythingIn("RoadRegistry.RoadNode.Events.V2", new RoadNodeIntegrationV2Projection());
        IntegrationProjectionEventCoverage.AssertHandlesEverythingIn("RoadRegistry.GradeJunction.Events.V2", new GradeJunctionIntegrationV2Projection());
        IntegrationProjectionEventCoverage.AssertHandlesEverythingIn("RoadRegistry.GradeSeparatedJunction.Events.V2", new GradeSeparatedJunctionIntegrationV2Projection());
    }

    [Fact]
    public async Task AnOrganizationKeepsWhatAChangeDoesNotCarryAndIsFlaggedWhenRemoved()
    {
        var scenario = Scenario();
        var id = new OrganizationId("44021");

        await scenario.GivenAsync(
            new OrganizationWasCreated { OrganizationId = id, Name = "Gent", OvoCode = "OVO002067", KboNumber = null, Provenance = Provenance },
            new OrganizationWasChanged { OrganizationId = id, IsMaintainer = true, Provenance = Provenance });

        var organization = await scenario.Find<OrganizationRecord>("44021");
        organization!.Name.Should().Be("Gent");
        organization.OvoCode.Should().Be("OVO002067");
        organization.IsMaintainer.Should().BeTrue();

        await scenario.GivenAsync(new OrganizationWasRemoved { OrganizationId = id, Provenance = Provenance });

        (await scenario.Find<OrganizationRecord>("44021"))!.IsRemoved.Should().BeTrue();
    }

    // The inwinning is the first this read model hears of a road node, and its type only follows.
    [Fact]
    public async Task ARoadNodeStartsWhenItIsMigratedAndGetsItsTypeAfterwards()
    {
        var scenario = Scenario();

        await scenario.GivenAsync(
            new RoadNodeWasMigrated
            {
                RoadNodeId = new RoadNodeId(1),
                Geometry = _testData.Segment1StartNodeAdded.Geometry,
                Grensknoop = true,
                Provenance = Provenance
            },
            new RoadNodeTypeWasChanged { RoadNodeId = new RoadNodeId(1), Type = RoadNodeTypeV2.Validatieknoop, Provenance = Provenance });

        var node = await scenario.Find<RoadNodeRecord>(1);
        node!.Grensknoop.Should().BeTrue();
        node.Geometry.SRID.Should().Be(3812);
        node.TypeId.Should().Be(RoadNodeTypeV2.Validatieknoop.Translation.Identifier);
        node.TypeLabel.Should().Be(RoadNodeTypeV2.Validatieknoop.Translation.Name);
    }

    [Fact]
    public async Task WhatIsUnknownCannotBeChangedOrRemoved()
    {
        var junctionGeometry = _testData.Fixture.Create<GradeJunctionWasAdded>().Geometry;
        var node = new RoadNodeId(1);
        var gradeJunction = new GradeJunctionId(1);
        var organization = new OrganizationId("44021");
        object[] events =
        [
            new RoadNodeTypeWasChanged { RoadNodeId = node, Type = RoadNodeTypeV2.Validatieknoop, Provenance = Provenance },
            new RoadNodeWasChanged { RoadNodeId = node, Grensknoop = true, Provenance = Provenance },
            new RoadNodeWasRemoved { RoadNodeId = node, Provenance = Provenance },
            new GradeJunctionWasChanged { GradeJunctionId = gradeJunction, RoadSegmentId2 = new RoadSegmentId(2), Provenance = Provenance },
            new GradeJunctionGeometryWasChanged { GradeJunctionId = gradeJunction, Geometry = junctionGeometry, Provenance = Provenance },
            new GradeJunctionWasRemoved { GradeJunctionId = gradeJunction, Provenance = Provenance },
            new GradeJunctionWasChangedToGradeSeparatedJunction { GradeJunctionId = gradeJunction, GradeSeparatedJunctionId = new GradeSeparatedJunctionId(1), Provenance = Provenance },
            new OrganizationWasChanged { OrganizationId = organization, Name = "Gent", Provenance = Provenance },
            new OrganizationWasRemoved { OrganizationId = organization, Provenance = Provenance }
        ];

        foreach (var @event in events)
        {
            var act = () => Scenario().GivenAsync(@event);

            await act.Should().ThrowAsync<InvalidOperationException>(@event.GetType().Name).WithMessage("*Record with id * is not found*");
        }
    }

    // The domain moves, changes and removes the junctions on a road segment that changes, also the ones that are still V1
    // and have no row here yet.
    [Fact]
    public async Task AGradeSeparatedJunctionThatIsNotMigratedYetIsLeftOutUntilItIs()
    {
        var geometry = _testData.Fixture.Create<GradeJunctionWasAdded>().Geometry;
        var id = new GradeSeparatedJunctionId(1);
        var gradeJunction = new GradeJunctionId(1);
        object[] events =
        [
            new GradeSeparatedJunctionWasChanged { GradeSeparatedJunctionId = id, LowerRoadSegmentId = new RoadSegmentId(2), Provenance = Provenance },
            new GradeSeparatedJunctionGeometryWasChanged { GradeSeparatedJunctionId = id, Geometry = geometry, Provenance = Provenance },
            new GradeSeparatedJunctionWasRemoved { GradeSeparatedJunctionId = id, Provenance = Provenance },
            new GradeSeparatedJunctionWasChangedToGradeJunction { GradeSeparatedJunctionId = id, GradeJunctionId = gradeJunction, Provenance = Provenance }
        ];

        foreach (var @event in events)
        {
            var skipped = Scenario();

            await skipped.GivenAsync(@event);

            (await skipped.Query<GradeSeparatedJunctionRecord>()).Should().BeEmpty(@event.GetType().Name);
            (await skipped.Query<GradeSeparatedJunctionVersionRecord>()).Should().BeEmpty(@event.GetType().Name);
        }

        // The order a junction on the border of an inwinning went through: moved first, collected later.
        var scenario = Scenario();
        await scenario.GivenAsync(
            new GradeSeparatedJunctionGeometryWasChanged { GradeSeparatedJunctionId = id, Geometry = geometry, Provenance = Provenance },
            new GradeSeparatedJunctionWasMigrated
            {
                GradeSeparatedJunctionId = id,
                LowerRoadSegmentId = new RoadSegmentId(1),
                UpperRoadSegmentId = new RoadSegmentId(2),
                Type = GradeSeparatedJunctionTypeV2.ByIdentifier[1],
                Provenance = Provenance
            },
            new GradeSeparatedJunctionGeometryWasChanged { GradeSeparatedJunctionId = id, Geometry = geometry, Provenance = Provenance });

        var junction = await scenario.Find<GradeSeparatedJunctionRecord>(1);
        junction!.IsRemoved.Should().BeFalse();
        junction.Geometry.Should().NotBeNull();
        (await scenario.Query<GradeSeparatedJunctionVersionRecord>()).Should().HaveCount(2);
    }

    // The first that V2 hears of an object can be that the inwinning removed it.
    [Fact]
    public async Task WhatWasNotIngewonnenCanBeRemovedBecauseOfMigration()
    {
        var scenario = Scenario();

        await scenario.GivenAsync(
            new RoadNodeWasRemovedBecauseOfMigration { RoadNodeId = new RoadNodeId(2), Geometry = _testData.Segment1StartNodeAdded.Geometry, Provenance = Provenance },
            new GradeSeparatedJunctionWasRemovedBecauseOfMigration { GradeSeparatedJunctionId = new GradeSeparatedJunctionId(1), Provenance = Provenance });

        (await scenario.Query<RoadNodeRecord>()).Should().BeEmpty();
        (await scenario.Query<GradeSeparatedJunctionRecord>()).Should().BeEmpty();
    }

    [Fact]
    public async Task ARoadNodeRemovedBecauseOfMigrationComesBackWhenItIsMigrated()
    {
        var scenario = Scenario();

        await scenario.GivenAsync(_testData.Segment1StartNodeAdded);
        await scenario.GivenAsync(new RoadNodeWasRemovedBecauseOfMigration
        {
            RoadNodeId = new RoadNodeId(1),
            Geometry = _testData.Segment1StartNodeAdded.Geometry,
            Provenance = Provenance
        });
        (await scenario.Find<RoadNodeRecord>(1))!.IsRemoved.Should().BeTrue();

        await scenario.GivenAsync(new RoadNodeWasMigrated
        {
            RoadNodeId = new RoadNodeId(1),
            Geometry = _testData.Segment1StartNodeAdded.Geometry,
            Grensknoop = false,
            Provenance = Provenance
        });
        (await scenario.Find<RoadNodeRecord>(1))!.IsRemoved.Should().BeFalse();
    }

    // The position is the sequence number of the event, which the scenario counts from 1.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task EveryEventAddsAVersionOfTheRowAsItLeftIt(bool sameBatch)
    {
        var scenario = Scenario();
        var organizationId = new OrganizationId("44021");
        var nodeId = new RoadNodeId(1);
        var junctionId = new GradeSeparatedJunctionId(1);
        var gradeJunction = _testData.Fixture.Create<GradeJunctionWasAdded>();
        object[] events =
        [
            new OrganizationWasCreated { OrganizationId = organizationId, Name = "Gent", OvoCode = "OVO002067", KboNumber = null, Provenance = Provenance },
            new OrganizationWasChanged { OrganizationId = organizationId, IsMaintainer = true, Provenance = Provenance },
            new RoadNodeWasMigrated { RoadNodeId = nodeId, Geometry = _testData.Segment1StartNodeAdded.Geometry, Grensknoop = true, Provenance = Provenance },
            new RoadNodeTypeWasChanged { RoadNodeId = nodeId, Type = RoadNodeTypeV2.Validatieknoop, Provenance = Provenance },
            new RoadNodeWasRemoved { RoadNodeId = nodeId, Provenance = Provenance },
            gradeJunction,
            new GradeJunctionWasChanged { GradeJunctionId = gradeJunction.GradeJunctionId, RoadSegmentId2 = new RoadSegmentId(999), Provenance = Provenance },
            new GradeSeparatedJunctionWasMigrated
            {
                GradeSeparatedJunctionId = junctionId,
                LowerRoadSegmentId = new RoadSegmentId(11),
                UpperRoadSegmentId = new RoadSegmentId(21),
                Type = GradeSeparatedJunctionTypeV2.ByIdentifier[1],
                Provenance = Provenance
            },
            new GradeSeparatedJunctionGeometryWasChanged { GradeSeparatedJunctionId = junctionId, Geometry = gradeJunction.Geometry, Provenance = Provenance },
            // Nothing here to flag, so no version either.
            new RoadNodeWasRemovedBecauseOfMigration { RoadNodeId = new RoadNodeId(2), Geometry = _testData.Segment1StartNodeAdded.Geometry, Provenance = Provenance }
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

        (await scenario.Query<OrganizationVersionRecord>(q => q.OrderBy(x => x.Position)))
            .Select(x => (x.Position, x.Code, x.Name, x.OvoCode, x.IsMaintainer))
            .Should().Equal((1, "44021", "Gent", "OVO002067", false), (2, "44021", "Gent", "OVO002067", true));

        var nodes = await scenario.Query<RoadNodeVersionRecord>(q => q.OrderBy(x => x.Position));
        nodes.Select(x => (x.Position, x.Id, x.TypeId, x.Grensknoop, x.IsRemoved)).Should().Equal(
            (3, 1, null, true, false),
            (4, 1, RoadNodeTypeV2.Validatieknoop.Translation.Identifier, true, false),
            (5, 1, RoadNodeTypeV2.Validatieknoop.Translation.Identifier, true, true));
        nodes.Should().OnlyContain(x => x.Geometry.SRID == 3812 && x.BoundingBoxMaximumX == x.Geometry.EnvelopeInternal.MaxX);

        (await scenario.Query<GradeJunctionVersionRecord>(q => q.OrderBy(x => x.Position)))
            .Select(x => (x.Position, x.Id, x.RoadSegmentId2, x.Geometry.SRID))
            .Should().Equal(
                (6, gradeJunction.GradeJunctionId.ToInt32(), gradeJunction.RoadSegmentId2.ToInt32(), 3812),
                (7, gradeJunction.GradeJunctionId.ToInt32(), 999, 3812));

        (await scenario.Query<GradeSeparatedJunctionVersionRecord>(q => q.OrderBy(x => x.Position)))
            .Select(x => (x.Position, x.Id, x.LowerRoadSegmentId, x.UpperRoadSegmentId, x.TypeId, HasGeometry: x.Geometry is not null))
            .Should().Equal((8, 1, 11, 21, 1, false), (9, 1, 11, 21, 1, true));
    }

    [Fact]
    public async Task AGradeJunctionKeepsTheRoadSegmentAChangeDoesNotCarryAndIsFlaggedWhenItBecomesGradeSeparated()
    {
        var scenario = Scenario();
        var added = _testData.Fixture.Create<GradeJunctionWasAdded>();
        var id = added.GradeJunctionId.ToInt32();

        await scenario.GivenAsync(added);
        await scenario.GivenAsync(new GradeJunctionWasChanged { GradeJunctionId = added.GradeJunctionId, RoadSegmentId2 = new RoadSegmentId(999), Provenance = Provenance });

        var junction = await scenario.Find<GradeJunctionRecord>(id);
        junction!.RoadSegmentId1.Should().Be(added.RoadSegmentId1.ToInt32());
        junction.RoadSegmentId2.Should().Be(999);
        junction.IsRemoved.Should().BeFalse();

        await scenario.GivenAsync(new GradeJunctionWasChangedToGradeSeparatedJunction
        {
            GradeJunctionId = added.GradeJunctionId,
            GradeSeparatedJunctionId = new GradeSeparatedJunctionId(1),
            Provenance = Provenance
        });

        (await scenario.Find<GradeJunctionRecord>(id))!.IsRemoved.Should().BeTrue();
    }

    [Fact]
    public async Task AGradeSeparatedJunctionStartsWhenItIsMigratedAndGetsItsGeometryAfterwards()
    {
        var scenario = Scenario();
        var id = new GradeSeparatedJunctionId(1);
        var geometry = _testData.Fixture.Create<GradeJunctionWasAdded>().Geometry;

        await scenario.GivenAsync(new GradeSeparatedJunctionWasMigrated
        {
            GradeSeparatedJunctionId = id,
            LowerRoadSegmentId = new RoadSegmentId(11),
            UpperRoadSegmentId = new RoadSegmentId(21),
            Type = GradeSeparatedJunctionTypeV2.ByIdentifier[1],
            Provenance = Provenance
        });
        (await scenario.Find<GradeSeparatedJunctionRecord>(1))!.Geometry.Should().BeNull();

        await scenario.GivenAsync(new GradeSeparatedJunctionGeometryWasChanged { GradeSeparatedJunctionId = id, Geometry = geometry, Provenance = Provenance });

        var junction = await scenario.Find<GradeSeparatedJunctionRecord>(1);
        junction!.LowerRoadSegmentId.Should().Be(11);
        junction.UpperRoadSegmentId.Should().Be(21);
        junction.TypeId.Should().Be(1);
        junction.Geometry!.SRID.Should().Be(3812);

        await scenario.GivenAsync(new GradeSeparatedJunctionWasRemoved { GradeSeparatedJunctionId = id, Provenance = Provenance });

        (await scenario.Find<GradeSeparatedJunctionRecord>(1))!.IsRemoved.Should().BeTrue();
    }
}
