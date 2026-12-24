namespace RoadRegistry.Projections.Tests.Projections.IntegrationV1;

using System;
using System.Linq;
using System.Threading.Tasks;
using Be.Vlaanderen.Basisregisters.GrAr.Provenance;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RoadRegistry.Extensions;
using RoadRegistry.Infrastructure.MartenDb.Projections;
using RoadRegistry.IntegrationV1.Projections;
using RoadRegistry.IntegrationV1.Schema.Records;
using RoadRegistry.Projections.Tests.Projections.IntegrationV2;
using RoadRegistry.Projections.Tests.Projections.ReadProjections;
using RoadRegistry.RoadSegment.Events.V1;
using RoadRegistry.RoadSegment.Events.V1.ValueObjects;
using RoadRegistry.RoadSegment.Events.V2;
using RoadRegistry.Tests.AggregateTests;
using RoadRegistry.ValueObjects;

public class RoadSegmentIntegrationV1ProjectionTests
{
    private static readonly DateTime RecordedOn = new(2001, 2, 3, 0, 0, 0, DateTimeKind.Utc);
    private static readonly ImportedOriginProperties Origin = new()
    {
        Application = "",
        Operator = "",
        Organization = "Agentschap voor Geografische Informatie Vlaanderen",
        OrganizationId = "AGIV",
        Since = new DateTime(2010, 5, 6, 0, 0, 0, DateTimeKind.Utc),
        TransactionId = 1
    };

    private readonly RoadNetworkTestDataV2 _testData = new();

    private ProvenanceData Provenance => new(_testData.Provenance);

    private static IntegrationV1ProjectionScenario Scenario(bool prefetchBatches = true) =>
        new(new RoadSegmentIntegrationV1Projection()) { PrefetchBatches = prefetchBatches };

    [Fact]
    public void EnsureAllV1EventsAreHandledExactlyOnce()
    {
        IntegrationProjectionEventCoverage.AssertHandlesEverythingIn("RoadRegistry.RoadSegment.Events.V1", new RoadSegmentIntegrationV1Projection());
    }

    [Fact]
    public void EveryHandledEventExposesItsRoadSegmentIdToThePrefetch()
    {
        new RoadSegmentIntegrationV1Projection().Handlers
            .Select(handler => handler.Message.GetGenericArguments().Single())
            .Where(eventType => RoadSegmentEventId.BuildAccessor(eventType) is null)
            .Should().BeEmpty();
    }

    [Fact]
    public async Task WhenImported_ThenStoredWithItsV1ValuesAndItsOwnHistory()
    {
        var scenario = Scenario();

        await scenario.GivenAsync(Imported());

        var segment = await Load(scenario);
        segment.StatusId.Should().Be(RoadSegmentStatus.InUse.Translation.Identifier);
        segment.StatusLabel.Should().Be(RoadSegmentStatus.InUse.Translation.Name);
        segment.MethodId.Should().Be(RoadSegmentGeometryDrawMethod.Measured.Translation.Identifier);
        segment.MorphologyId.Should().Be(RoadSegmentMorphology.Motorway.Translation.Identifier);
        segment.CategoryId.Should().Be(RoadSegmentCategory.EuropeanMainRoad.Translation.Identifier);
        segment.AccessRestrictionId.Should().Be(RoadSegmentAccessRestriction.PublicRoad.Translation.Identifier);
        segment.MaintainerId.Should().Be("44021");
        (segment.StartNodeId, segment.EndNodeId).Should().Be((1, 0));
        segment.LeftSideStreetNameId.Should().Be(123);
        segment.RightSideStreetNameId.Should().BeNull();
        segment.Geometry.SRID.Should().Be(31370);
        segment.CreatedOnTimestamp.Should().Be(new DateTimeOffset(RecordedOn));
        segment.VersionTimestamp.Should().Be(new DateTimeOffset(Origin.Since));
        segment.OrganizationId.Should().Be("AGIV");

        var lane = segment.Lanes.Should().ContainSingle().Subject;
        (lane.Id, lane.Count, lane.DirectionId).Should().Be((11, 2, RoadSegmentLaneDirection.Forward.Translation.Identifier));
        lane.CreatedOnTimestamp.Should().Be(new DateTimeOffset(Origin.Since));
        var width = segment.Widths.Should().ContainSingle().Subject;
        (width.Id, width.Width, width.WidthLabel).Should().Be((21, 5, new RoadSegmentWidth(5).ToDutchString()));
        segment.Surfaces.Should().ContainSingle().Which.TypeId.Should().Be(RoadSegmentSurfaceType.SolidSurface.Translation.Identifier);
        segment.EuropeanRoads.Should().ContainSingle().Which.Number.Should().Be("E40");
        segment.NationalRoads.Should().ContainSingle().Which.Number.Should().Be("N1");
        var numberedRoad = segment.NumberedRoads.Should().ContainSingle().Subject;
        (numberedRoad.Number, numberedRoad.SequenceNumber).Should().Be(("A0001231", 3));
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task WhenAttributesAreModified_ThenOnlyWhatTheEventCarriesChanges(bool prefetchBatches, bool sameBatch)
    {
        var scenario = Scenario(prefetchBatches);

        await Given(scenario, sameBatch, Imported(), new RoadSegmentAttributesModified
        {
            RoadSegmentId = 1,
            Version = 2,
            Status = RoadSegmentStatus.OutOfUse,
            Morphology = null,
            Category = null,
            AccessRestriction = null,
            MaintenanceAuthority = null,
            LeftSide = new RoadSegmentSideAttributes { StreetNameId = null },
            RightSide = null,
            Lanes =
            [
                new RoadSegmentLaneAttributes { AttributeId = 12, AsOfGeometryVersion = 1, FromPosition = 0, ToPosition = 1, Count = 3, Direction = RoadSegmentLaneDirection.Backward }
            ],
            Surfaces = null,
            Widths = null,
            Provenance = Provenance
        });

        var segment = await Load(scenario);
        segment.Version.Should().Be(2);
        segment.StatusId.Should().Be(RoadSegmentStatus.OutOfUse.Translation.Identifier);
        segment.MorphologyId.Should().Be(RoadSegmentMorphology.Motorway.Translation.Identifier);
        segment.LeftSideStreetNameId.Should().BeNull();
        segment.CreatedOnTimestamp.Should().Be(new DateTimeOffset(RecordedOn));
        segment.VersionTimestamp.Should().Be(Provenance.Timestamp.ToDateTimeOffset());
        // What the event does not name anymore is flagged, not gone.
        segment.Lanes.Select(x => (x.Id, x.IsRemoved)).Should().BeEquivalentTo([(11, true), (12, false)]);
        segment.Widths.Should().ContainSingle().Which.IsRemoved.Should().BeFalse();
    }

    [Fact]
    public async Task WhenStreetNamesChange_ThenASideThatIsNotCarriedAndTheOrganizationAreKept()
    {
        var scenario = Scenario();

        await scenario.GivenAsync(Imported());
        await scenario.GivenAsync(new RoadSegmentStreetNamesChanged
        {
            RoadSegmentId = 1,
            GeometryDrawMethod = RoadSegmentGeometryDrawMethod.Measured,
            Version = 2,
            LeftSideStreetNameId = null,
            RightSideStreetNameId = 456,
            Provenance = Provenance
        });

        var segment = await Load(scenario);
        segment.LeftSideStreetNameId.Should().Be(123);
        segment.RightSideStreetNameId.Should().Be(456);
        segment.OrganizationId.Should().Be("AGIV");
        segment.Version.Should().Be(2);
    }

    [Fact]
    public async Task WhenANumberedRoadIsRemovedAndAddedAgain_ThenItsRowIsReused()
    {
        var scenario = Scenario();

        await scenario.GivenAsync(Imported());
        await scenario.GivenAsync(new RoadSegmentRemovedFromNumberedRoad { RoadSegmentId = 1, AttributeId = 61, Number = "A0001231", RoadSegmentVersion = 2, Provenance = Provenance });

        var removed = await Load(scenario);
        removed.Version.Should().Be(2);
        removed.NumberedRoads.Should().ContainSingle().Which.IsRemoved.Should().BeTrue();

        await scenario.GivenAsync(new RoadSegmentAddedToNumberedRoad
        {
            RoadSegmentId = 1,
            AttributeId = 61,
            TemporaryAttributeId = 1,
            Number = "A0001231",
            Direction = RoadSegmentNumberedRoadDirection.Backward,
            Ordinal = 4,
            RoadSegmentVersion = null,
            Provenance = Provenance
        });

        var added = await Load(scenario);
        added.Version.Should().Be(2);
        var road = added.NumberedRoads.Should().ContainSingle().Subject;
        (road.IsRemoved, road.SequenceNumber).Should().Be((false, 4));
    }

    [Fact]
    public async Task WhenRemovedInV1_ThenItIsFlaggedWithEverythingUnderIt()
    {
        var scenario = Scenario();

        await scenario.GivenAsync(Imported());
        await scenario.GivenAsync(new RoadSegmentRemoved { RoadSegmentId = 1, GeometryDrawMethod = RoadSegmentGeometryDrawMethod.Measured, Provenance = Provenance });

        var segment = await Load(scenario);
        segment.IsRemoved.Should().BeTrue();
        // The suspicious case "straatnaam zonder wegsegment" counts a removed road segment as linked to its street names.
        segment.LeftSideStreetNameId.Should().Be(123);
        segment.Lanes.Should().ContainSingle().Which.IsRemoved.Should().BeTrue();
        segment.EuropeanRoads.Should().ContainSingle().Which.IsRemoved.Should().BeTrue();
    }

    // In the old system the road segment moved to another stream; it was not removed.
    [Fact]
    public async Task WhenOutlinedRoadSegmentRemoved_ThenTheRoadSegmentIsKept()
    {
        var scenario = Scenario();

        await scenario.GivenAsync(Imported());
        await scenario.GivenAsync(new OutlinedRoadSegmentRemoved { RoadSegmentId = 1, Provenance = Provenance });

        (await Load(scenario)).IsRemoved.Should().BeFalse();
    }

    // With a road number added in between, so a batch also holds a row the database does not know yet.
    [Theory]
    [InlineData("migrated", true, true)]
    [InlineData("migrated", true, false)]
    [InlineData("migrated", false, true)]
    [InlineData("migrated", false, false)]
    [InlineData("removed because of migration", true, false)]
    [InlineData("removed", true, false)]
    public async Task WhenIngewonnenOrRemovedByV2_ThenItIsGoneWithEverythingUnderIt(string how, bool prefetchBatches, bool sameBatch)
    {
        object @event = how switch
        {
            "migrated" => Migrated(),
            "removed" => new RoadSegmentWasRemoved { RoadSegmentId = new RoadSegmentId(1), Provenance = Provenance },
            _ => new RoadSegmentWasRemovedBecauseOfMigration
            {
                RoadSegmentId = new RoadSegmentId(1),
                Geometry = _testData.Segment1Added.Geometry,
                StartNodeId = new RoadNodeId(1),
                EndNodeId = new RoadNodeId(2),
                Provenance = Provenance
            }
        };
        var road = new RoadSegmentAddedToEuropeanRoad { RoadSegmentId = 1, AttributeId = 42, TemporaryAttributeId = 1, Number = "E19", RoadSegmentVersion = 2, Provenance = Provenance };

        var scenario = Scenario(prefetchBatches);
        await Given(scenario, sameBatch, Imported(), road, @event);
        await AssertNothingIsLeft(scenario);

        // Imported earlier, the rest in one batch. What comes after it is gone does not bring it back.
        var importedEarlier = Scenario(prefetchBatches);
        await importedEarlier.GivenAsync(Imported());
        await importedEarlier.GivenAsync(road, @event, road);
        await AssertNothingIsLeft(importedEarlier);
    }

    // The same as in the projections of the Integration.ProjectionHost.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhenUnknown_ThenOnlyAChangeThatCarriesTheWholeRoadSegmentOrARemovalPasses(bool prefetchBatches)
    {
        object[] failing =
        [
            StreetNamesChanged(),
            new RoadSegmentAddedToEuropeanRoad { RoadSegmentId = 1, AttributeId = 42, TemporaryAttributeId = 1, Number = "E19", RoadSegmentVersion = 2, Provenance = Provenance }
        ];
        foreach (var @event in failing)
        {
            var act = () => Scenario(prefetchBatches).GivenAsync(@event);

            await act.Should().ThrowAsync<InvalidOperationException>(@event.GetType().Name).WithMessage("RoadSegmentRecord with id 1 is not found*");
        }

        var scenario = Scenario(prefetchBatches);
        await scenario.GivenAsync(
            new RoadSegmentRemoved { RoadSegmentId = 1, GeometryDrawMethod = RoadSegmentGeometryDrawMethod.Measured, Provenance = Provenance },
            new RoadSegmentRemovedFromEuropeanRoad { RoadSegmentId = 1, AttributeId = 42, Number = "E19", RoadSegmentVersion = null, Provenance = Provenance });
        await AssertNothingIsLeft(scenario);

        await scenario.GivenAsync(Modified());
        var segment = await Load(scenario);
        segment.Version.Should().Be(2);
        segment.CreatedOnTimestamp.Should().Be(Provenance.Timestamp.ToDateTimeOffset());
        segment.IsRemoved.Should().BeFalse();
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task WhenChangedInV1AfterItIsIngewonnen_ThenItIsSkippedAndLoggedAsAnError(bool prefetchBatches, bool sameBatch)
    {
        var logger = new CapturingLogger<RoadSegmentIntegrationV1ProjectionTests>();
        var scenario = new IntegrationV1ProjectionScenario(new RoadSegmentIntegrationV1Projection { Logger = logger }) { PrefetchBatches = prefetchBatches };

        await Given(scenario, sameBatch, Imported(), Migrated(), Modified(), StreetNamesChanged());

        await AssertNothingIsLeft(scenario);
        logger.Entries.Should().HaveCount(2).And.OnlyContain(x => x.Level == LogLevel.Error && x.Message.Contains("already ingewonnen"));
    }

    // The position is the sequence number of the event, which the scenario counts from 1. The fourth event changes
    // nothing, so it has no version.
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task EveryEventAddsAVersionWithWhatIsOnTheRoadSegmentAndTheInwinningClosesItsHistory(bool prefetchBatches, bool sameBatch)
    {
        var scenario = Scenario(prefetchBatches);

        await Given(scenario, sameBatch,
            Imported(),
            new RoadSegmentRemovedFromNumberedRoad { RoadSegmentId = 1, AttributeId = 61, Number = "A0001231", RoadSegmentVersion = 2, Provenance = Provenance },
            new RoadSegmentAddedToEuropeanRoad { RoadSegmentId = 1, AttributeId = 42, TemporaryAttributeId = 1, Number = "E19", RoadSegmentVersion = 3, Provenance = Provenance },
            new OutlinedRoadSegmentRemoved { RoadSegmentId = 1, Provenance = Provenance },
            Migrated());

        var versions = await LoadVersions(scenario);
        versions.Select(x => (x.Position, x.Id, x.Version, x.IsMigrated, x.IsRemoved)).Should().Equal(
            (1, 1, 1, false, false),
            (2, 1, 2, false, false),
            (3, 1, 3, false, false),
            (5, 1, 3, true, false));

        var imported = versions[0];
        imported.StatusId.Should().Be(RoadSegmentStatus.InUse.Translation.Identifier);
        imported.MaintainerId.Should().Be("44021");
        imported.Geometry.SRID.Should().Be(31370);
        imported.CreatedOnTimestamp.Should().Be(new DateTimeOffset(RecordedOn));
        imported.VersionTimestamp.Should().Be(new DateTimeOffset(Origin.Since));
        var lane = imported.Lanes.Should().ContainSingle().Subject;
        (lane.Position, lane.Id, lane.RoadSegmentId, lane.Count).Should().Be((1, 11, 1, 2));
        imported.Surfaces.Should().ContainSingle();
        imported.Widths.Should().ContainSingle().Which.Width.Should().Be(5);
        imported.EuropeanRoads.Select(x => x.Number).Should().Equal("E40");
        imported.NationalRoads.Select(x => x.Number).Should().Equal("N1");
        imported.NumberedRoads.Should().ContainSingle().Which.IsRemoved.Should().BeFalse();

        // What an event takes off the road segment is in the version of that event, as removed, and in none after it.
        versions[1].NumberedRoads.Should().ContainSingle().Which.IsRemoved.Should().BeTrue();
        versions[2].NumberedRoads.Should().BeEmpty();
        versions[2].EuropeanRoads.Select(x => x.Number).Should().BeEquivalentTo("E40", "E19");

        // The last one is the road segment as V1 left it, at the moment it was ingewonnen.
        var migrated = versions[3];
        migrated.Lanes.Should().ContainSingle().Which.Position.Should().Be(5);
        migrated.EuropeanRoads.Should().HaveCount(2);
        migrated.NumberedRoads.Should().BeEmpty();
        migrated.StatusId.Should().Be(imported.StatusId);
        migrated.CreatedOnTimestamp.Should().Be(imported.CreatedOnTimestamp);
        migrated.VersionTimestamp.Should().Be(Provenance.Timestamp.ToDateTimeOffset());

        await AssertNothingIsLeft(scenario);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhenRemovedInV1AndThenByTheInwinning_ThenBothAddAVersion(bool sameBatch)
    {
        var scenario = Scenario();

        await Given(scenario, sameBatch,
            Imported(),
            new RoadSegmentRemoved { RoadSegmentId = 1, GeometryDrawMethod = RoadSegmentGeometryDrawMethod.Measured, Provenance = Provenance },
            new RoadSegmentWasRemovedBecauseOfMigration
            {
                RoadSegmentId = new RoadSegmentId(1),
                Geometry = _testData.Segment1Added.Geometry,
                StartNodeId = new RoadNodeId(1),
                EndNodeId = new RoadNodeId(2),
                Provenance = Provenance
            });

        var versions = await LoadVersions(scenario);
        versions.Select(x => (x.Position, x.IsMigrated, x.IsRemoved)).Should().Equal((1, false, false), (2, false, true), (3, true, true));
        versions[1].Lanes.Should().ContainSingle().Which.IsRemoved.Should().BeTrue();
        versions[1].EuropeanRoads.Should().ContainSingle().Which.IsRemoved.Should().BeTrue();
        versions[2].Lanes.Should().BeEmpty();
        versions[2].EuropeanRoads.Should().BeEmpty();
    }

    [Fact]
    public async Task WhenLeavingWithoutGoingToV2_ThenTheLastVersionIsFlaggedRemovedToo()
    {
        var scenario = Scenario();

        await scenario.GivenAsync(Imported());
        await scenario.GivenAsync(new RoadSegmentWasRemoved { RoadSegmentId = new RoadSegmentId(1), Provenance = Provenance });

        var versions = await LoadVersions(scenario);
        versions.Select(x => (x.Position, x.IsMigrated, x.IsRemoved)).Should().Equal((1, false, false), (2, true, true));
        versions[1].Lanes.Should().ContainSingle().Which.IsRemoved.Should().BeFalse();
    }

    // No row is changed, so there is nothing to keep a version of.
    [Fact]
    public async Task WhatIsSkippedAddsNoVersion()
    {
        var logger = new CapturingLogger<RoadSegmentIntegrationV1ProjectionTests>();
        var scenario = new IntegrationV1ProjectionScenario(new RoadSegmentIntegrationV1Projection { Logger = logger });

        await scenario.GivenAsync(
            new RoadSegmentRemoved { RoadSegmentId = 1, GeometryDrawMethod = RoadSegmentGeometryDrawMethod.Measured, Provenance = Provenance },
            Migrated());
        (await scenario.Query<RoadSegmentVersionRecord>()).Should().BeEmpty();

        await scenario.GivenAsync(Imported(), Migrated(), StreetNamesChanged());
        (await scenario.Query<RoadSegmentVersionRecord>()).Select(x => x.Position).Should().BeEquivalentTo([3L, 4L]);
    }

    private static async Task<System.Collections.Generic.List<RoadSegmentVersionRecord>> LoadVersions(IntegrationV1ProjectionScenario scenario)
    {
        return await scenario.Query<RoadSegmentVersionRecord>(q => q
            .Include(x => x.Lanes)
            .Include(x => x.Surfaces)
            .Include(x => x.Widths)
            .Include(x => x.EuropeanRoads)
            .Include(x => x.NationalRoads)
            .Include(x => x.NumberedRoads)
            .OrderBy(x => x.Position));
    }

    private RoadSegmentStreetNamesChanged StreetNamesChanged()
    {
        return new RoadSegmentStreetNamesChanged
        {
            RoadSegmentId = 1,
            GeometryDrawMethod = RoadSegmentGeometryDrawMethod.Measured,
            Version = 3,
            LeftSideStreetNameId = 456,
            RightSideStreetNameId = null,
            Provenance = Provenance
        };
    }

    private RoadSegmentModified Modified()
    {
        return new RoadSegmentModified
        {
            RoadSegmentId = 1,
            OriginalId = null,
            ConvertedFromOutlined = false,
            Version = 2,
            GeometryVersion = 2,
            Geometry = _testData.Segment1Added.Geometry.EnsureLambert72(),
            GeometryDrawMethod = RoadSegmentGeometryDrawMethod.Measured,
            Status = RoadSegmentStatus.InUse,
            Morphology = RoadSegmentMorphology.Motorway,
            Category = RoadSegmentCategory.EuropeanMainRoad,
            AccessRestriction = RoadSegmentAccessRestriction.PublicRoad,
            StartNodeId = 1,
            EndNodeId = 2,
            LeftSide = new RoadSegmentSideAttributes { StreetNameId = 123 },
            RightSide = new RoadSegmentSideAttributes { StreetNameId = null },
            MaintenanceAuthority = new MaintenanceAuthority { Code = "44021", Name = "Gent" },
            Lanes = [],
            Surfaces = [],
            Widths = [],
            Provenance = Provenance
        };
    }

    private static async Task AssertNothingIsLeft(IntegrationV1ProjectionScenario scenario)
    {
        (await scenario.Query<RoadSegmentRecord>()).Should().BeEmpty();
        (await scenario.Query<RoadSegmentLaneRecord>()).Should().BeEmpty();
        (await scenario.Query<RoadSegmentSurfaceRecord>()).Should().BeEmpty();
        (await scenario.Query<RoadSegmentWidthRecord>()).Should().BeEmpty();
        (await scenario.Query<RoadSegmentEuropeanRoadRecord>()).Should().BeEmpty();
        (await scenario.Query<RoadSegmentNationalRoadRecord>()).Should().BeEmpty();
        (await scenario.Query<RoadSegmentNumberedRoadRecord>()).Should().BeEmpty();
    }

    private ImportedRoadSegment Imported()
    {
        return new ImportedRoadSegment
        {
            RoadSegmentId = 1,
            Geometry = _testData.Segment1Added.Geometry.EnsureLambert72(),
            GeometryDrawMethod = RoadSegmentGeometryDrawMethod.Measured,
            GeometryVersion = 1,
            Version = 1,
            Status = RoadSegmentStatus.InUse,
            Morphology = RoadSegmentMorphology.Motorway,
            Category = RoadSegmentCategory.EuropeanMainRoad,
            AccessRestriction = RoadSegmentAccessRestriction.PublicRoad,
            StartNodeId = 1,
            EndNodeId = 0,
            LeftSide = new ImportedRoadSegmentSideAttribute { Municipality = "", MunicipalityNISCode = "", StreetName = "", StreetNameId = 123 },
            RightSide = new ImportedRoadSegmentSideAttribute { Municipality = "", MunicipalityNISCode = "", StreetName = "", StreetNameId = null },
            MaintenanceAuthority = new MaintenanceAuthority { Code = "44021", Name = "Gent" },
            Lanes =
            [
                new ImportedRoadSegmentLaneAttribute { AttributeId = 11, AsOfGeometryVersion = 1, FromPosition = 0, ToPosition = 1, Count = 2, Direction = RoadSegmentLaneDirection.Forward, Origin = Origin }
            ],
            Widths =
            [
                new ImportedRoadSegmentWidthAttribute { AttributeId = 21, AsOfGeometryVersion = 1, FromPosition = 0, ToPosition = 1, Width = 5, Origin = Origin }
            ],
            Surfaces =
            [
                new ImportedRoadSegmentSurfaceAttribute
                {
                    AsOfGeometryVersion = 1,
                    AttributeId = 31,
                    FromPosition = 0,
                    ToPosition = 1,
                    Type = RoadSegmentSurfaceType.SolidSurface,
                    Origin = Origin
                }
            ],
            PartOfEuropeanRoads = [new ImportedRoadSegmentEuropeanRoadAttribute { AttributeId = 41, Number = "E40", Origin = Origin }],
            PartOfNationalRoads = [new ImportedRoadSegmentNationalRoadAttribute { AttributeId = 51, Number = "N1", Origin = Origin }],
            PartOfNumberedRoads = [new ImportedRoadSegmentNumberedRoadAttribute { AttributeId = 61, Number = "A0001231", Direction = RoadSegmentNumberedRoadDirection.Forward, Ordinal = 3, Origin = Origin }],
            Origin = Origin,
            RecordingDate = RecordedOn,
            When = DateTimeOffset.UnixEpoch,
            Provenance = Provenance
        };
    }

    private RoadSegmentWasMigrated Migrated()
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
            Provenance = added.Provenance
        };
    }

    private static async Task Given(IntegrationV1ProjectionScenario scenario, bool sameBatch, params object[] events)
    {
        if (sameBatch)
        {
            await scenario.GivenAsync(events);
            return;
        }

        foreach (var @event in events)
        {
            await scenario.GivenAsync(@event);
        }
    }

    private static async Task<RoadSegmentRecord> Load(IntegrationV1ProjectionScenario scenario)
    {
        var segments = await scenario.Query<RoadSegmentRecord>(q => q
            .Include(x => x.Lanes)
            .Include(x => x.Surfaces)
            .Include(x => x.Widths)
            .Include(x => x.EuropeanRoads)
            .Include(x => x.NationalRoads)
            .Include(x => x.NumberedRoads));
        return segments.Should().ContainSingle().Subject;
    }
}
