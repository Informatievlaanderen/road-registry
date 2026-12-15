namespace RoadRegistry.Projections.Tests.Projections.IntegrationV2;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AutoFixture;
using Be.Vlaanderen.Basisregisters.GrAr.Provenance;
using FluentAssertions;
using JasperFx.Events;
using Microsoft.EntityFrameworkCore;
using RoadRegistry.Infrastructure.MartenDb.Projections;
using RoadRegistry.IntegrationV2.Projections;
using RoadRegistry.IntegrationV2.Schema.Records;
using RoadRegistry.RoadSegment.Events.V2;
using RoadRegistry.RoadSegment.ValueObjects;
using RoadRegistry.Tests.AggregateTests;
using RoadRegistry.ValueObjects;
using RoadSegmentV1 = RoadRegistry.RoadSegment.Events.V1;

public class RoadSegmentIntegrationV2ProjectionTests
{
    private static readonly RoadNodeId ConnectedStartNodeId = new(100);
    private static readonly RoadNodeId ConnectedEndNodeId = new(200);

    private readonly RoadNetworkTestDataV2 _testData = new();

    private IntegrationV2ProjectionScenario Scenario(bool prefetchBatches = true) =>
        new(new RoadSegmentIntegrationV2Projection()) { PrefetchBatches = prefetchBatches };

    private ProvenanceData Provenance => new(_testData.Provenance);

    private ProvenanceData LaterProvenance => new(new Provenance(
        _testData.Provenance.Timestamp.Plus(NodaTime.Duration.FromDays(1)),
        _testData.Provenance.Application,
        _testData.Provenance.Reason,
        _testData.Provenance.Operator,
        _testData.Provenance.Modification,
        _testData.Provenance.Organisation));

    [Fact]
    public void EnsureAllRoadSegmentEventsAreHandledExactlyOnce()
    {
        IntegrationV2ProjectionEventCoverage.AssertHandlesEverythingIn("RoadRegistry.RoadSegment.Events", new RoadSegmentIntegrationV2Projection());
    }

    [Fact]
    public void EveryHandledEventExposesItsRoadSegmentIdToThePrefetch()
    {
        var eventTypes = new RoadSegmentIntegrationV2Projection().Handlers
            .Select(handler => handler.Message.GetGenericArguments().Single())
            .ToArray();

        eventTypes.Should().NotBeEmpty();
        eventTypes.Where(eventType => RoadSegmentEventId.BuildAccessor(eventType) is null).Should().BeEmpty();
    }

    [Fact]
    public async Task WhenRoadSegmentWasAdded_ThenStoredWithEverythingUnderIt()
    {
        var scenario = Scenario();
        var added = _testData.Segment1Added;

        await scenario.GivenAsync(added);

        var segment = await Load(scenario);
        segment.IsV2.Should().BeTrue();
        segment.IsRemoved.Should().BeFalse();
        segment.StatusId.Should().Be(added.Status.Translation.Identifier);
        segment.StatusLabel.Should().Be(added.Status.Translation.Name);
        segment.MethodId.Should().Be(added.GeometryDrawMethod.Translation.Identifier);
        segment.StartNodeId.Should().Be(1);
        segment.EndNodeId.Should().Be(2);
        segment.Geometry.SRID.Should().Be(3812);
        segment.BoundingBoxMaximumX.Should().Be(segment.Geometry.EnvelopeInternal.MaxX);
        segment.BoundingBoxMinimumY.Should().Be(segment.Geometry.EnvelopeInternal.MinY);
        segment.OrganizationId.Should().Be(added.Provenance.Operator);
        segment.CreatedOnTimestamp.Should().Be(added.Provenance.Timestamp.ToDateTimeOffset());
        segment.VersionTimestamp.Should().Be(added.Provenance.Timestamp.ToDateTimeOffset());
        segment.VersionAsString.Should().NotBeNullOrEmpty();

        segment.Morphologies.Should().HaveCount(added.Morphology.Values.Count);
        segment.Categories.Should().HaveCount(added.Category.Values.Count);
        segment.AccessRestrictions.Should().HaveCount(added.AccessRestriction.Values.Count);
        segment.Surfaces.Should().HaveCount(added.SurfaceType.Values.Count);
        segment.StreetNames.Select(x => x.StreetNameId).Should().BeEquivalentTo(added.StreetNameId.Values.Select(x => x.Value.ToInt32()));
        segment.Maintainers.Select(x => x.MaintainerId).Should().BeEquivalentTo(added.MaintenanceAuthorityId.Values.Select(x => x.Value.ToString()));
        segment.TrafficDirections.Select(x => x.TrafficType).Distinct().Should().BeEquivalentTo(
            RoadSegmentTrafficDirectionRecord.Car, RoadSegmentTrafficDirectionRecord.Bike, RoadSegmentTrafficDirectionRecord.Pedestrian);
        segment.EuropeanRoads.Select(x => x.Number).Should().BeEquivalentTo(added.EuropeanRoadNumbers.Select(x => x.ToString()));
        segment.NationalRoads.Select(x => x.Number).Should().BeEquivalentTo(added.NationalRoadNumbers.Select(x => x.ToString()));
    }

    // Only an attribute the event carries is rewritten, also when the road segment was added earlier in the same batch.
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task WhenRoadSegmentWasChanged_ThenOnlyWhatTheEventCarriesIsReplaced(bool prefetchBatches, bool sameBatch)
    {
        var scenario = Scenario(prefetchBatches);
        var added = _testData.Segment1Added;
        var changed = new RoadSegmentWasChanged
        {
            RoadSegmentId = added.RoadSegmentId,
            Morphology = new RoadSegmentDynamicAttributeValues<RoadSegmentMorphologyV2>(RoadSegmentMorphologyV2.Parse(added.Morphology.Values.First().Value), added.Geometry),
            Provenance = LaterProvenance
        };

        await Given(scenario, sameBatch, added, changed);

        var segment = await Load(scenario);
        segment.Morphologies.Should().ContainSingle();
        segment.Categories.Should().HaveCount(added.Category.Values.Count);
        segment.StreetNames.Should().HaveCount(added.StreetNameId.Values.Count);
        segment.TrafficDirections.Should().HaveCount(added.CarTrafficDirection.Values.Count + added.BikeTrafficDirection.Values.Count + added.PedestrianTrafficDirection.Values.Count);
        segment.StatusId.Should().Be(added.Status.Translation.Identifier);
        segment.CreatedOnTimestamp.Should().Be(Provenance.Timestamp.ToDateTimeOffset());
        segment.VersionTimestamp.Should().Be(LaterProvenance.Timestamp.ToDateTimeOffset());

        // What was replaced is gone, not left behind without a road segment.
        (await scenario.Query<RoadSegmentMorphologyRecord>()).Should().ContainSingle();
    }

    // A replay from before the projection-state position delivers the created event again.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhenRoadSegmentWasAddedTwice_ThenNothingIsDuplicated(bool prefetchBatches)
    {
        var once = Scenario(prefetchBatches);
        await once.GivenAsync(_testData.Segment1Added);

        var twice = Scenario(prefetchBatches);
        await twice.GivenAsync(_testData.Segment1Added);
        await twice.GivenAsync(_testData.Segment1Added);

        (await twice.Query<RoadSegmentStreetNameRecord>()).Should().HaveSameCount(await once.Query<RoadSegmentStreetNameRecord>());
        (await twice.Query<RoadSegmentTrafficDirectionRecord>()).Should().HaveSameCount(await once.Query<RoadSegmentTrafficDirectionRecord>());
        (await twice.Query<RoadSegmentEuropeanRoadRecord>()).Should().HaveSameCount(await once.Query<RoadSegmentEuropeanRoadRecord>());
    }

    [Fact]
    public async Task WhenABatchIsRedelivered_ThenItIsSkipped()
    {
        var scenario = Scenario();
        await scenario.GivenAsync(_testData.Segment1Added);
        await scenario.SeedAsync(async context => (await context.RoadSegments.FindAsync(1))!.StatusLabel = "edited-marker");

        await scenario.RedeliverLastBatchAsync();

        (await Load(scenario)).StatusLabel.Should().Be("edited-marker");
    }

    // The suspicious case "straatnaam zonder wegsegment" counts a removed road segment as linked to its street names,
    // so those rows have to survive the removal.
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task WhenRoadSegmentWasRemoved_ThenItIsFlaggedAndKeepsItsStreetNames(bool prefetchBatches, bool sameBatch)
    {
        var scenario = Scenario(prefetchBatches);
        var added = _testData.Segment1Added;

        await Given(scenario, sameBatch, added, new RoadSegmentWasRemoved { RoadSegmentId = added.RoadSegmentId, Provenance = LaterProvenance });

        var segment = await Load(scenario);
        segment.IsRemoved.Should().BeTrue();
        segment.VersionTimestamp.Should().Be(LaterProvenance.Timestamp.ToDateTimeOffset());
        segment.StreetNames.Select(x => x.StreetNameId).Should().BeEquivalentTo(added.StreetNameId.Values.Select(x => x.Value.ToInt32()));
        segment.EuropeanRoads.Should().NotBeEmpty().And.OnlyContain(x => x.IsRemoved);
        segment.NationalRoads.Should().NotBeEmpty().And.OnlyContain(x => x.IsRemoved);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhenTheStreetNameOfARemovedRoadSegmentIsUnlinked_ThenItIsLetGoAndTheRoadSegmentStaysRemoved(bool prefetchBatches)
    {
        var scenario = Scenario(prefetchBatches);
        var added = _testData.Segment1Added;

        await scenario.GivenAsync(added);
        await scenario.GivenAsync(new RoadSegmentWasRemoved { RoadSegmentId = added.RoadSegmentId, Provenance = Provenance });
        await scenario.GivenAsync(new RoadSegmentStreetNameWasUnlinked
        {
            RoadSegmentId = added.RoadSegmentId,
            StreetNameId = added.StreetNameId.Values.First().Value,
            StreetNameIdAttributeValues = new RoadSegmentDynamicAttributeValues<StreetNameLocalId>(StreetNameLocalId.NotApplicable, added.Geometry),
            Provenance = Provenance
        });

        var segment = await Load(scenario);
        segment.IsRemoved.Should().BeTrue();
        segment.StreetNames.Should().OnlyContain(x => x.StreetNameId == StreetNameLocalId.NotApplicable.ToInt32());
    }

    public static TheoryData<string> AllStatusChanges()
    {
        var data = new TheoryData<string>();
        foreach (var statusChange in RoadSegmentStatusChange.All)
        {
            data.Add(statusChange.Name);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(AllStatusChanges))]
    public async Task WhenTheStatusIsChanged_ThenTheStatusAndTheRoadNodesFollow(string change)
    {
        var statusChange = RoadSegmentStatusChange.Parse(change);
        var scenario = Scenario();

        await scenario.GivenAsync(_testData.Segment1Added with { Status = statusChange.From });
        await scenario.GivenAsync(BuildStatusChangeEvent(statusChange));

        var segment = await Load(scenario);
        segment.StatusId.Should().Be(statusChange.To.Translation.Identifier);
        segment.StatusLabel.Should().Be(statusChange.To.Translation.Name);

        (int?, int?) expectedNodes = statusChange.Connects
            ? (ConnectedStartNodeId.ToInt32(), ConnectedEndNodeId.ToInt32())
            : statusChange.Disconnects ? (null, null) : (1, 2);
        (segment.StartNodeId, segment.EndNodeId).Should().Be(expectedNodes);
    }

    [Fact]
    public async Task WhenRoadSegmentWasRetiredBecauseOfMerger_ThenItIsHistorizedAndNotRemoved()
    {
        var scenario = Scenario();
        await scenario.GivenAsync(_testData.Segment1Added);
        await scenario.GivenAsync(new RoadSegmentWasRetiredBecauseOfMerger { RoadSegmentId = new RoadSegmentId(1), MergedRoadSegmentId = new RoadSegmentId(2), Provenance = Provenance });

        await AssertHistorized(scenario);
    }

    [Fact]
    public async Task WhenRoadSegmentWasRetiredBecauseOfSplit_ThenItIsHistorizedAndNotRemoved()
    {
        var scenario = Scenario();
        await scenario.GivenAsync(_testData.Segment1Added);
        await scenario.GivenAsync(new RoadSegmentWasRetiredBecauseOfSplit { RoadSegmentId = new RoadSegmentId(1), Provenance = Provenance });

        await AssertHistorized(scenario);
    }

    [Fact]
    public async Task WhenAEuropeanRoadIsRemovedAndAddedAgain_ThenItsRowIsReused()
    {
        var scenario = Scenario();
        var number = _testData.Segment1Added.EuropeanRoadNumbers.Single();

        await scenario.GivenAsync(_testData.Segment1Added);
        await scenario.GivenAsync(new RoadSegmentWasRemovedFromEuropeanRoad { RoadSegmentId = new RoadSegmentId(1), Number = number, Provenance = Provenance });
        (await Load(scenario)).EuropeanRoads.Should().ContainSingle().Which.IsRemoved.Should().BeTrue();

        await scenario.GivenAsync(new RoadSegmentWasAddedToEuropeanRoad { RoadSegmentId = new RoadSegmentId(1), Number = number, Provenance = Provenance });
        (await Load(scenario)).EuropeanRoads.Should().ContainSingle().Which.IsRemoved.Should().BeFalse();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhenAnUnknownRoadSegmentIsChanged_ThenNothingIsStored(bool prefetchBatches)
    {
        var scenario = Scenario(prefetchBatches);

        await scenario.GivenAsync(new RoadSegmentWasMeasured { RoadSegmentId = new RoadSegmentId(1), Provenance = Provenance });

        (await scenario.Query<RoadSegmentRecord>()).Should().BeEmpty();
    }

    [Fact]
    public async Task WhenRoadSegmentIsImported_ThenItsValuesAreMappedToV2()
    {
        var scenario = Scenario();
        var imported = ImportedRoadSegment();

        await scenario.GivenAsync(imported);

        var segment = await Load(scenario);
        var length = segment.Geometry.Length;
        segment.IsV2.Should().BeFalse();
        segment.StatusId.Should().Be(RoadSegmentStatusV2.Gerealiseerd.Translation.Identifier);
        segment.MethodId.Should().Be(RoadSegmentGeometryDrawMethodV2.Ingemeten.Translation.Identifier);
        segment.StartNodeId.Should().Be(1);
        // V1 stores 0 for a road node that is not there.
        segment.EndNodeId.Should().BeNull();
        segment.TrafficDirections.Should().BeEmpty();
        segment.Morphologies.Should().ContainSingle().Which.ToPosition.Should().Be(length);
        segment.Categories.Should().ContainSingle();
        segment.AccessRestrictions.Should().ContainSingle();
        segment.Surfaces.Should().ContainSingle().Which.ToPosition.Should().Be(length);
        segment.Maintainers.Should().ContainSingle().Which.MaintainerId.Should().Be("44021");
        segment.StreetNames.Select(x => (x.SideId, x.StreetNameId)).Should().BeEquivalentTo([(1, 123), (2, -9)]);
    }

    // An import followed by the inwinning: the V1 values are replaced and the road segment turns into a V2 one.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhenAnImportedRoadSegmentIsMigrated_ThenItIsV2(bool sameBatch)
    {
        var scenario = Scenario();

        await Given(scenario, sameBatch, ImportedRoadSegment(), Migrated());

        var segment = await Load(scenario);
        segment.IsV2.Should().BeTrue();
        segment.TrafficDirections.Should().NotBeEmpty();
        segment.StreetNames.Should().HaveCount(_testData.Segment1Added.StreetNameId.Values.Count);
        segment.Maintainers.Should().HaveCount(_testData.Segment1Added.MaintenanceAuthorityId.Values.Count);
    }

    [Fact]
    public async Task WhenRemovedBecauseOfMigrationAndMigratedLater_ThenItIsNotRemovedAnymore()
    {
        var scenario = Scenario();

        await scenario.GivenAsync(ImportedRoadSegment());
        await scenario.GivenAsync(new RoadSegmentWasRemovedBecauseOfMigration
        {
            RoadSegmentId = new RoadSegmentId(1),
            Geometry = _testData.Segment1Added.Geometry,
            StartNodeId = new RoadNodeId(1),
            EndNodeId = new RoadNodeId(2),
            Provenance = Provenance
        });

        var removed = await Load(scenario);
        removed.IsRemoved.Should().BeTrue();
        removed.IsV2.Should().BeTrue();

        await scenario.GivenAsync(Migrated());

        (await Load(scenario)).IsRemoved.Should().BeFalse();
    }

    [Fact]
    public async Task WhenOneStreetNameOfAV1RoadSegmentChanges_ThenTheOtherSideIsKept()
    {
        var scenario = Scenario();

        await scenario.GivenAsync(ImportedRoadSegment());
        await scenario.GivenAsync(new RoadSegmentV1.RoadSegmentStreetNamesChanged
        {
            RoadSegmentId = 1,
            GeometryDrawMethod = RoadSegmentGeometryDrawMethod.Measured,
            Version = 2,
            LeftSideStreetNameId = null,
            RightSideStreetNameId = 123,
            Provenance = Provenance
        });

        // Both sides the same is one row for both.
        (await Load(scenario)).StreetNames.Should().ContainSingle()
            .Which.Should().Match<RoadSegmentStreetNameRecord>(x => x.SideId == 3 && x.StreetNameId == 123);
    }

    // In the old system the road segment moved to another stream; it was not removed.
    [Fact]
    public async Task WhenOutlinedRoadSegmentRemoved_ThenTheRoadSegmentIsKept()
    {
        var scenario = Scenario();

        await scenario.GivenAsync(ImportedRoadSegment());
        await scenario.GivenAsync(new RoadSegmentV1.OutlinedRoadSegmentRemoved { RoadSegmentId = 1, Provenance = Provenance });

        (await Load(scenario)).IsRemoved.Should().BeFalse();
    }

    private RoadSegmentV1.ImportedRoadSegment ImportedRoadSegment()
    {
        var origin = new RoadSegmentV1.ValueObjects.ImportedRoadSegmentSideAttribute { Municipality = "", MunicipalityNISCode = "", StreetName = "", StreetNameId = null };
        return new RoadSegmentV1.ImportedRoadSegment
        {
            RoadSegmentId = 1,
            Geometry = _testData.Segment1Added.Geometry,
            GeometryDrawMethod = RoadSegmentGeometryDrawMethod.Measured,
            GeometryVersion = 1,
            Version = 1,
            Status = RoadSegmentStatus.InUse,
            Morphology = RoadSegmentMorphology.Motorway,
            Category = RoadSegmentCategory.EuropeanMainRoad,
            AccessRestriction = RoadSegmentAccessRestriction.PublicRoad,
            StartNodeId = 1,
            EndNodeId = 0,
            LeftSide = new RoadSegmentV1.ValueObjects.ImportedRoadSegmentSideAttribute { Municipality = "", MunicipalityNISCode = "", StreetName = "", StreetNameId = 123 },
            RightSide = origin,
            MaintenanceAuthority = new RoadSegmentV1.ValueObjects.MaintenanceAuthority { Code = "44021", Name = "Gent" },
            Lanes = [],
            Widths = [],
            Surfaces =
            [
                new RoadSegmentV1.ValueObjects.ImportedRoadSegmentSurfaceAttribute
                {
                    AsOfGeometryVersion = 1,
                    AttributeId = 1,
                    FromPosition = 0,
                    ToPosition = 1,
                    Type = RoadSegmentSurfaceType.SolidSurface,
                    Origin = null!
                }
            ],
            PartOfEuropeanRoads = [],
            PartOfNationalRoads = [],
            PartOfNumberedRoads = [],
            Origin = null!,
            RecordingDate = DateTime.UnixEpoch,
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

    // Built the way the domain builds it, so the table that maps a transition to its event is exercised here too.
    private object BuildStatusChangeEvent(RoadSegmentStatusChange statusChange)
    {
        var segment = _testData.Segment1Added;

        if (statusChange.Connects)
        {
            return statusChange.BuildEvent(new RoadSegmentConnectedChangeData
            {
                RoadSegmentId = segment.RoadSegmentId,
                Geometry = segment.Geometry,
                StartNodeId = ConnectedStartNodeId,
                EndNodeId = ConnectedEndNodeId,
                Attributes = new RoadSegmentAttributes
                {
                    GeometryDrawMethod = segment.GeometryDrawMethod,
                    AccessRestriction = segment.AccessRestriction,
                    Category = segment.Category,
                    Morphology = segment.Morphology,
                    StreetNameId = segment.StreetNameId,
                    MaintenanceAuthorityId = segment.MaintenanceAuthorityId,
                    SurfaceType = segment.SurfaceType,
                    CarTrafficDirection = segment.CarTrafficDirection,
                    BikeTrafficDirection = segment.BikeTrafficDirection,
                    PedestrianTrafficDirection = segment.PedestrianTrafficDirection
                },
                Provenance = Provenance
            });
        }

        if (statusChange.Disconnects)
        {
            return statusChange.BuildEvent(new RoadSegmentDisconnectedChangeData
            {
                RoadSegmentId = segment.RoadSegmentId,
                PreviousStartNodeId = new RoadNodeId(1),
                PreviousEndNodeId = new RoadNodeId(2),
                Provenance = Provenance
            });
        }

        return statusChange.BuildEvent(new RoadSegmentUnconnectedChangeData { RoadSegmentId = segment.RoadSegmentId, Provenance = Provenance });
    }

    private static async Task Given(IntegrationV2ProjectionScenario scenario, bool sameBatch, params object[] events)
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

    private static async Task AssertHistorized(IntegrationV2ProjectionScenario scenario)
    {
        var segment = await Load(scenario);
        segment.IsRemoved.Should().BeFalse();
        segment.StatusId.Should().Be(RoadSegmentStatusV2.Gehistoreerd.Translation.Identifier);
        segment.StartNodeId.Should().BeNull();
        segment.EndNodeId.Should().BeNull();
        segment.Morphologies.Should().NotBeEmpty();
    }

    private static async Task<RoadSegmentRecord> Load(IntegrationV2ProjectionScenario scenario)
    {
        var segments = await scenario.Query<RoadSegmentRecord>(q => q
            .Include(x => x.Morphologies)
            .Include(x => x.Categories)
            .Include(x => x.AccessRestrictions)
            .Include(x => x.Surfaces)
            .Include(x => x.StreetNames)
            .Include(x => x.Maintainers)
            .Include(x => x.TrafficDirections)
            .Include(x => x.EuropeanRoads)
            .Include(x => x.NationalRoads));
        return segments.Should().ContainSingle().Subject;
    }
}
