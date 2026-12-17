namespace RoadRegistry.Projections.Tests.Projections.IntegrationV2;

using System;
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
        var gradeSeparatedJunction = new GradeSeparatedJunctionId(1);
        var organization = new OrganizationId("44021");
        object[] events =
        [
            new RoadNodeTypeWasChanged { RoadNodeId = node, Type = RoadNodeTypeV2.Validatieknoop, Provenance = Provenance },
            new RoadNodeWasChanged { RoadNodeId = node, Grensknoop = true, Provenance = Provenance },
            new RoadNodeWasRemoved { RoadNodeId = node, Provenance = Provenance },
            new GradeJunctionWasChanged { GradeJunctionId = gradeJunction, RoadSegmentId2 = new RoadSegmentId(2), Provenance = Provenance },
            new GradeJunctionGeometryWasChanged { GradeJunctionId = gradeJunction, Geometry = junctionGeometry, Provenance = Provenance },
            new GradeJunctionWasRemoved { GradeJunctionId = gradeJunction, Provenance = Provenance },
            new GradeJunctionWasChangedToGradeSeparatedJunction { GradeJunctionId = gradeJunction, GradeSeparatedJunctionId = gradeSeparatedJunction, Provenance = Provenance },
            new GradeSeparatedJunctionWasChanged { GradeSeparatedJunctionId = gradeSeparatedJunction, LowerRoadSegmentId = new RoadSegmentId(2), Provenance = Provenance },
            new GradeSeparatedJunctionGeometryWasChanged { GradeSeparatedJunctionId = gradeSeparatedJunction, Geometry = junctionGeometry, Provenance = Provenance },
            new GradeSeparatedJunctionWasRemoved { GradeSeparatedJunctionId = gradeSeparatedJunction, Provenance = Provenance },
            new GradeSeparatedJunctionWasChangedToGradeJunction { GradeSeparatedJunctionId = gradeSeparatedJunction, GradeJunctionId = gradeJunction, Provenance = Provenance },
            new OrganizationWasChanged { OrganizationId = organization, Name = "Gent", Provenance = Provenance },
            new OrganizationWasRemoved { OrganizationId = organization, Provenance = Provenance }
        ];

        foreach (var @event in events)
        {
            var act = () => Scenario().GivenAsync(@event);

            await act.Should().ThrowAsync<InvalidOperationException>(@event.GetType().Name).WithMessage("*Record with id * is not found*");
        }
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
