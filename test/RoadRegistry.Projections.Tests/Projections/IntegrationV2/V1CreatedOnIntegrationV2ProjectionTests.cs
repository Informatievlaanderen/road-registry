namespace RoadRegistry.Projections.Tests.Projections.IntegrationV2;

using System;
using System.Linq;
using System.Threading.Tasks;
using Be.Vlaanderen.Basisregisters.GrAr.Provenance;
using FluentAssertions;
using NodaTime;
using RoadRegistry.Extensions;
using RoadRegistry.GradeSeparatedJunction.Events.V1;
using RoadRegistry.GradeSeparatedJunction.Events.V2;
using RoadRegistry.IntegrationV2.Projections;
using RoadRegistry.IntegrationV2.Schema.Records;
using RoadRegistry.RoadNode.Events.V1;
using RoadRegistry.RoadNode.Events.V2;
using RoadRegistry.RoadSegment.Events.V1;
using RoadRegistry.RoadSegment.Events.V1.ValueObjects;
using RoadRegistry.RoadSegment.Events.V2;
using RoadRegistry.Tests.AggregateTests;
using RoadRegistry.ValueObjects;

// created_on says since when an object exists, also when it only comes to V2 by being ingewonnen.
public class V1CreatedOnIntegrationV2ProjectionTests
{
    private static readonly DateTimeOffset CreatedInV1 = new(2001, 2, 3, 0, 0, 0, TimeSpan.Zero);

    private readonly RoadNetworkTestDataV2 _testData = new();

    private ProvenanceData Inwinning => new(_testData.Provenance);

    private ProvenanceData V1Provenance => new(new Provenance(
        Instant.FromDateTimeOffset(CreatedInV1),
        _testData.Provenance.Application,
        _testData.Provenance.Reason,
        _testData.Provenance.Operator,
        _testData.Provenance.Modification,
        _testData.Provenance.Organisation));

    private static IntegrationV2ProjectionScenario Scenario(bool prefetchBatches) => new(
        new V1CreatedOnIntegrationV2Projection(),
        new RoadNodeIntegrationV2Projection(),
        new RoadSegmentIntegrationV2Projection(),
        new GradeSeparatedJunctionIntegrationV2Projection()) { PrefetchBatches = prefetchBatches };

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task WhenIngewonnen_ThenCreatedOnIsThatOfV1AndTheVersionThatOfTheInwinning(bool prefetchBatches, bool sameBatch)
    {
        var scenario = Scenario(prefetchBatches);
        var v1 = new object[] { NodeAdded(), SegmentAdded(), JunctionAdded() };
        var migrated = new object[] { NodeMigrated(), SegmentMigrated(), JunctionMigrated() };

        if (sameBatch)
        {
            await scenario.GivenAsync([.. v1, .. migrated]);
        }
        else
        {
            // Twice, because a replay delivers the V1 events again.
            await scenario.GivenAsync(v1);
            await scenario.GivenAsync(v1);
            await scenario.GivenAsync(migrated);
        }

        var records = new IntegrationRecord?[]
        {
            await scenario.Find<RoadNodeRecord>(1),
            await scenario.Find<RoadSegmentRecord>(1),
            await scenario.Find<GradeSeparatedJunctionRecord>(1)
        };
        foreach (var record in records)
        {
            record!.CreatedOnTimestamp.Should().Be(CreatedInV1);
            record.VersionTimestamp.Should().Be(Inwinning.Timestamp.ToDateTimeOffset());
        }
    }

    // Its provenance is that of the last change before the import.
    [Fact]
    public async Task WhenTheRoadSegmentWasImported_ThenCreatedOnIsItsRecordingDate()
    {
        var scenario = Scenario(prefetchBatches: true);
        var added = SegmentAdded();

        await scenario.GivenAsync(new ImportedRoadSegment
        {
            RoadSegmentId = added.RoadSegmentId,
            Version = added.Version,
            GeometryVersion = added.GeometryVersion,
            Geometry = added.Geometry,
            StartNodeId = added.StartNodeId,
            EndNodeId = added.EndNodeId,
            GeometryDrawMethod = added.GeometryDrawMethod,
            Status = added.Status,
            Morphology = added.Morphology,
            Category = added.Category,
            AccessRestriction = added.AccessRestriction,
            MaintenanceAuthority = added.MaintenanceAuthority,
            LeftSide = ImportedSide(),
            RightSide = ImportedSide(),
            Lanes = [],
            Surfaces = [],
            Widths = [],
            PartOfEuropeanRoads = [],
            PartOfNationalRoads = [],
            PartOfNumberedRoads = [],
            RecordingDate = CreatedInV1.UtcDateTime,
            Origin = null!,
            When = default,
            Provenance = Inwinning
        });
        await scenario.GivenAsync(SegmentMigrated());

        (await scenario.Find<RoadSegmentRecord>(1))!.CreatedOnTimestamp.Should().Be(CreatedInV1);
    }

    [Fact]
    public async Task WhenItDidNotExistInV1_ThenCreatedOnIsThatOfTheEvent()
    {
        var scenario = Scenario(prefetchBatches: true);

        await scenario.GivenAsync(SegmentMigrated());

        (await scenario.Find<RoadSegmentRecord>(1))!.CreatedOnTimestamp.Should().Be(Inwinning.Timestamp.ToDateTimeOffset());
        (await scenario.Query<V1CreatedOnRecord>()).Should().BeEmpty();
    }

    private static ImportedRoadSegmentSideAttribute ImportedSide() => new() { Municipality = "", MunicipalityNISCode = "", StreetName = "", StreetNameId = null };

    private RoadNodeAdded NodeAdded() => new()
    {
        RoadNodeId = 1,
        TemporaryId = 1,
        Geometry = _testData.Segment1StartNodeAdded.Geometry.EnsureLambert72(),
        Type = RoadNodeType.EndNode,
        Version = 1,
        Provenance = V1Provenance
    };

    private RoadNodeWasMigrated NodeMigrated() => new()
    {
        RoadNodeId = new RoadNodeId(1),
        Geometry = _testData.Segment1StartNodeAdded.Geometry,
        Grensknoop = false,
        Provenance = Inwinning
    };

    private GradeSeparatedJunctionAdded JunctionAdded() => new()
    {
        Id = 1,
        TemporaryId = 1,
        LowerRoadSegmentId = 1,
        UpperRoadSegmentId = 2,
        Type = GradeSeparatedJunctionType.Bridge,
        Geometry = null,
        Provenance = V1Provenance
    };

    private GradeSeparatedJunctionWasMigrated JunctionMigrated() => new()
    {
        GradeSeparatedJunctionId = new GradeSeparatedJunctionId(1),
        LowerRoadSegmentId = new RoadSegmentId(1),
        UpperRoadSegmentId = new RoadSegmentId(2),
        Type = GradeSeparatedJunctionTypeV2.ByIdentifier[1],
        Provenance = Inwinning
    };

    private RoadSegmentAdded SegmentAdded() => new()
    {
        RoadSegmentId = 1,
        TemporaryId = 1,
        Version = 1,
        GeometryVersion = 1,
        Geometry = _testData.Segment1Added.Geometry.EnsureLambert72(),
        StartNodeId = 1,
        EndNodeId = 2,
        GeometryDrawMethod = RoadSegmentGeometryDrawMethod.Measured,
        Status = RoadSegmentStatus.InUse,
        Morphology = RoadSegmentMorphology.Motorway,
        Category = RoadSegmentCategory.EuropeanMainRoad,
        AccessRestriction = RoadSegmentAccessRestriction.PublicRoad,
        MaintenanceAuthority = new MaintenanceAuthority { Code = "44021", Name = "Gent" },
        LeftSide = new RoadSegmentSideAttributes { StreetNameId = null },
        RightSide = new RoadSegmentSideAttributes { StreetNameId = null },
        Lanes = [],
        Surfaces = [],
        Widths = [],
        Provenance = V1Provenance
    };

    private RoadSegmentWasMigrated SegmentMigrated()
    {
        var added = _testData.Segment1Added;
        return new RoadSegmentWasMigrated
        {
            RoadSegmentId = added.RoadSegmentId,
            OriginalRoadSegmentIdReference = added.OriginalRoadSegmentIdReference!,
            Geometry = added.Geometry,
            StartNodeId = added.StartNodeId,
            EndNodeId = added.EndNodeId,
            GeometryDrawMethod = added.GeometryDrawMethod,
            Status = added.Status,
            AccessRestriction = added.AccessRestriction,
            Category = added.Category,
            Morphology = added.Morphology,
            StreetNameId = added.StreetNameId,
            MaintenanceAuthorityId = added.MaintenanceAuthorityId,
            SurfaceType = added.SurfaceType,
            CarTrafficDirection = added.CarTrafficDirection,
            BikeTrafficDirection = added.BikeTrafficDirection,
            PedestrianTrafficDirection = added.PedestrianTrafficDirection,
            EuropeanRoadNumbers = added.EuropeanRoadNumbers,
            NationalRoadNumbers = added.NationalRoadNumbers,
            Provenance = Inwinning
        };
    }
}
