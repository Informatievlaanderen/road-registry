namespace RoadRegistry.Projections.Tests.Projections.IntegrationV2;

using System.Threading.Tasks;
using AutoFixture;
using Be.Vlaanderen.Basisregisters.GrAr.Provenance;
using FluentAssertions;
using RoadRegistry.GradeJunction.Events.V2;
using RoadRegistry.GradeSeparatedJunction.Events.V1;
using RoadRegistry.GradeSeparatedJunction.Events.V2;
using RoadRegistry.IntegrationV2.Projections;
using RoadRegistry.IntegrationV2.Schema.Records;
using RoadRegistry.Organization.Events.V2;
using RoadRegistry.RoadNode.Events.V1;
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
        IntegrationV2ProjectionEventCoverage.AssertHandlesEverythingIn("RoadRegistry.Organization.Events", new OrganizationIntegrationV2Projection());
        IntegrationV2ProjectionEventCoverage.AssertHandlesEverythingIn("RoadRegistry.RoadNode.Events", new RoadNodeIntegrationV2Projection());
        IntegrationV2ProjectionEventCoverage.AssertHandlesEverythingIn("RoadRegistry.GradeJunction.Events", new GradeJunctionIntegrationV2Projection());
        IntegrationV2ProjectionEventCoverage.AssertHandlesEverythingIn("RoadRegistry.GradeSeparatedJunction.Events", new GradeSeparatedJunctionIntegrationV2Projection());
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

    [Fact]
    public async Task ARoadNodeGoesFromV1ToV2AndKeepsItsTypeUntilItChanges()
    {
        var scenario = Scenario();

        await scenario.GivenAsync(new ImportedRoadNode
        {
            RoadNodeId = 1,
            Geometry = _testData.Segment1StartNodeAdded.Geometry,
            Type = RoadNodeType.EndNode,
            Version = 1,
            Origin = null!,
            When = default,
            Provenance = Provenance
        });

        var imported = await scenario.Find<RoadNodeRecord>(1);
        imported!.IsV2.Should().BeFalse();
        imported.Grensknoop.Should().BeNull();
        imported.TypeId.Should().NotBeNull();
        imported.Geometry.SRID.Should().Be(3812);

        await scenario.GivenAsync(new RoadNodeWasMigrated
        {
            RoadNodeId = new RoadNodeId(1),
            Geometry = _testData.Segment1StartNodeAdded.Geometry,
            Grensknoop = true,
            Provenance = Provenance
        });

        var migrated = await scenario.Find<RoadNodeRecord>(1);
        migrated!.IsV2.Should().BeTrue();
        migrated.Grensknoop.Should().BeTrue();
        migrated.TypeId.Should().Be(imported.TypeId);

        await scenario.GivenAsync(new RoadNodeTypeWasChanged { RoadNodeId = new RoadNodeId(1), Type = RoadNodeTypeV2.Validatieknoop, Provenance = Provenance });

        var changed = await scenario.Find<RoadNodeRecord>(1);
        changed!.TypeId.Should().Be(RoadNodeTypeV2.Validatieknoop.Translation.Identifier);
        changed.TypeLabel.Should().Be(RoadNodeTypeV2.Validatieknoop.Translation.Name);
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
    public async Task AV1GradeSeparatedJunctionMayLackAGeometryAndBecomesV2WhenMigrated()
    {
        var scenario = Scenario();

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

        var imported = await scenario.Find<GradeSeparatedJunctionRecord>(1);
        imported!.IsV2.Should().BeFalse();
        imported.Geometry.Should().BeNull();
        imported.TypeId.Should().NotBeNull();

        await scenario.GivenAsync(new GradeSeparatedJunctionWasMigrated
        {
            GradeSeparatedJunctionId = new GradeSeparatedJunctionId(1),
            LowerRoadSegmentId = new RoadSegmentId(11),
            UpperRoadSegmentId = new RoadSegmentId(21),
            Type = GradeSeparatedJunctionTypeV2.ByIdentifier[imported.TypeId!.Value],
            Provenance = Provenance
        });

        var migrated = await scenario.Find<GradeSeparatedJunctionRecord>(1);
        migrated!.IsV2.Should().BeTrue();
        migrated.LowerRoadSegmentId.Should().Be(11);
        migrated.UpperRoadSegmentId.Should().Be(21);

        await scenario.GivenAsync(new GradeSeparatedJunctionWasRemoved { GradeSeparatedJunctionId = new GradeSeparatedJunctionId(1), Provenance = Provenance });

        (await scenario.Find<GradeSeparatedJunctionRecord>(1))!.IsRemoved.Should().BeTrue();
    }
}
