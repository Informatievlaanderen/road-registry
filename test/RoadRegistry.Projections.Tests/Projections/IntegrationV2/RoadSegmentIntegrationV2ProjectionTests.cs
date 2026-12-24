namespace RoadRegistry.Projections.Tests.Projections.IntegrationV2;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AutoFixture;
using Be.Vlaanderen.Basisregisters.GrAr.Provenance;
using FluentAssertions;
using JasperFx.Events;
using RoadRegistry.Infrastructure.MartenDb.Projections;
using RoadRegistry.IntegrationV2.Projections;
using RoadRegistry.IntegrationV2.Schema.Records;
using RoadRegistry.RoadSegment.Events.V2;
using RoadRegistry.RoadSegment.ValueObjects;
using RoadRegistry.Tests.AggregateTests;
using RoadRegistry.ValueObjects;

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
        IntegrationProjectionEventCoverage.AssertHandlesEverythingIn("RoadRegistry.RoadSegment.Events.V2", new RoadSegmentIntegrationV2Projection());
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
        segment.IsRemoved.Should().BeFalse();
        segment.StatusId.Should().Be(added.Status.Translation.Identifier);
        segment.StatusLabel.Should().Be(added.Status.Translation.Name);
        segment.Attributes.GeometryDrawMethod.Should().Be(new RoadSegmentAttributeCode(added.GeometryDrawMethod.Translation.Identifier, added.GeometryDrawMethod.Translation.Name));
        segment.StartNodeId.Should().Be(1);
        segment.EndNodeId.Should().Be(2);
        segment.Geometry.SRID.Should().Be(3812);
        segment.BoundingBoxMaximumX.Should().Be(segment.Geometry.EnvelopeInternal.MaxX);
        segment.BoundingBoxMinimumY.Should().Be(segment.Geometry.EnvelopeInternal.MinY);
        segment.OrganizationId.Should().Be(added.Provenance.Operator);
        segment.CreatedOnTimestamp.Should().Be(added.Provenance.Timestamp.ToDateTimeOffset());
        segment.VersionTimestamp.Should().Be(added.Provenance.Timestamp.ToDateTimeOffset());
        segment.VersionAsString.Should().NotBeNullOrEmpty();

        segment.Attributes.Morphology.Should().HaveCount(added.Morphology.Values.Count);
        segment.Attributes.Category.Should().HaveCount(added.Category.Values.Count);
        segment.Attributes.AccessRestriction.Should().HaveCount(added.AccessRestriction.Values.Count);
        segment.Attributes.SurfaceType.Should().HaveCount(added.SurfaceType.Values.Count);
        segment.Attributes.StreetNameId.Select(x => x.Value).Should().BeEquivalentTo(added.StreetNameId.Values.Select(x => x.Value.ToInt32()));
        segment.Attributes.MaintenanceAuthorityId.Select(x => x.Value).Should().BeEquivalentTo(added.MaintenanceAuthorityId.Values.Select(x => x.Value.ToString()));
        segment.Attributes.CarTrafficDirection.Should().HaveCount(added.CarTrafficDirection.Values.Count);
        segment.Attributes.BikeTrafficDirection.Should().HaveCount(added.BikeTrafficDirection.Values.Count);
        segment.Attributes.PedestrianTrafficDirection.Should().HaveCount(added.PedestrianTrafficDirection.Values.Count);
        segment.Attributes.EuropeanRoadNumbers.Should().BeEquivalentTo(added.EuropeanRoadNumbers.Select(x => x.ToString()));
        segment.Attributes.NationalRoadNumbers.Should().BeEquivalentTo(added.NationalRoadNumbers.Select(x => x.ToString()));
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
        segment.Attributes.Morphology.Should().ContainSingle();
        segment.Attributes.Category.Should().HaveCount(added.Category.Values.Count);
        segment.Attributes.StreetNameId.Should().HaveCount(added.StreetNameId.Values.Count);
        segment.Attributes.CarTrafficDirection.Should().HaveCount(added.CarTrafficDirection.Values.Count);
        segment.Attributes.EuropeanRoadNumbers.Should().HaveCount(added.EuropeanRoadNumbers.Count);
        segment.StatusId.Should().Be(added.Status.Translation.Identifier);
        segment.CreatedOnTimestamp.Should().Be(Provenance.Timestamp.ToDateTimeOffset());
        segment.VersionTimestamp.Should().Be(LaterProvenance.Timestamp.ToDateTimeOffset());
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

        (await Load(twice)).Attributes.ToJson().Should().Be((await Load(once)).Attributes.ToJson());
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
    // so those have to survive the removal.
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task WhenRoadSegmentWasRemoved_ThenItIsFlaggedAndKeepsItsAttributes(bool prefetchBatches, bool sameBatch)
    {
        var scenario = Scenario(prefetchBatches);
        var added = _testData.Segment1Added;

        await Given(scenario, sameBatch, added, new RoadSegmentWasRemoved { RoadSegmentId = added.RoadSegmentId, Provenance = LaterProvenance });

        var segment = await Load(scenario);
        segment.IsRemoved.Should().BeTrue();
        segment.VersionTimestamp.Should().Be(LaterProvenance.Timestamp.ToDateTimeOffset());
        segment.Attributes.StreetNameId.Select(x => x.Value).Should().BeEquivalentTo(added.StreetNameId.Values.Select(x => x.Value.ToInt32()));
        segment.Attributes.EuropeanRoadNumbers.Should().HaveCount(added.EuropeanRoadNumbers.Count);
        segment.Attributes.NationalRoadNumbers.Should().HaveCount(added.NationalRoadNumbers.Count);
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
        segment.Attributes.StreetNameId.Should().OnlyContain(x => x.Value == StreetNameLocalId.NotApplicable.ToInt32());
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

    // The road numbers have no version of their own, so it is the road segment that changes.
    [Fact]
    public async Task WhenARoadNumberIsRemovedAndAdded_ThenTheListAndTheVersionFollow()
    {
        var scenario = Scenario();
        var id = new RoadSegmentId(1);
        var european = _testData.Segment1Added.EuropeanRoadNumbers.Single();
        var national = _testData.Segment1Added.NationalRoadNumbers.First();

        await scenario.GivenAsync(_testData.Segment1Added);
        await scenario.GivenAsync(
            new RoadSegmentWasRemovedFromEuropeanRoad { RoadSegmentId = id, Number = european, Provenance = LaterProvenance },
            new RoadSegmentWasRemovedFromNationalRoad { RoadSegmentId = id, Number = national, Provenance = LaterProvenance });

        var removed = await Load(scenario);
        removed.Attributes.EuropeanRoadNumbers.Should().BeEmpty();
        removed.Attributes.NationalRoadNumbers.Should().NotContain(national.ToString());
        removed.Attributes.StreetNameId.Should().NotBeEmpty();
        removed.VersionTimestamp.Should().Be(LaterProvenance.Timestamp.ToDateTimeOffset());

        // Twice, because a replay delivers it again.
        await scenario.GivenAsync(
            new RoadSegmentWasAddedToEuropeanRoad { RoadSegmentId = id, Number = european, Provenance = LaterProvenance },
            new RoadSegmentWasAddedToEuropeanRoad { RoadSegmentId = id, Number = european, Provenance = LaterProvenance },
            new RoadSegmentWasAddedToNationalRoad { RoadSegmentId = id, Number = national, Provenance = LaterProvenance });

        var added = await Load(scenario);
        added.Attributes.EuropeanRoadNumbers.Should().Equal(european.ToString());
        added.Attributes.NationalRoadNumbers.Should().Contain(national.ToString());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhenAnUnknownRoadSegmentIsChangedOrRemoved_ThenItFails(bool prefetchBatches)
    {
        var id = new RoadSegmentId(1);
        object[] events =
        [
            new RoadSegmentWasMeasured { RoadSegmentId = id, Provenance = Provenance },
            new RoadSegmentWasRetiredBecauseOfSplit { RoadSegmentId = id, Provenance = Provenance },
            new RoadSegmentWasRemoved { RoadSegmentId = id, Provenance = Provenance }
        ];

        foreach (var @event in events)
        {
            var act = () => Scenario(prefetchBatches).GivenAsync(@event);

            await act.Should().ThrowAsync<InvalidOperationException>(@event.GetType().Name).WithMessage("RoadSegmentRecord with id 1 is not found*");
        }
    }

    // The inwinning is the first this read model hears of a road segment that comes from V1.
    [Fact]
    public async Task WhenRoadSegmentWasMigrated_ThenStoredWithEverythingUnderIt()
    {
        var scenario = Scenario();
        var added = _testData.Segment1Added;

        await scenario.GivenAsync(Migrated());

        var segment = await Load(scenario);
        segment.StatusId.Should().Be(added.Status.Translation.Identifier);
        segment.Attributes.CarTrafficDirection.Should().NotBeEmpty();
        segment.Attributes.StreetNameId.Should().HaveCount(added.StreetNameId.Values.Count);
        segment.Attributes.MaintenanceAuthorityId.Should().HaveCount(added.MaintenanceAuthorityId.Values.Count);
        segment.Attributes.EuropeanRoadNumbers.Should().HaveCount(added.EuropeanRoadNumbers.Count);
    }

    // Without ever having been ingewonnen there is nothing to flag; once it is, the row is kept and comes back.
    [Fact]
    public async Task WhenRemovedBecauseOfMigration_ThenOnlyARoadSegmentThatIsHereIsFlagged()
    {
        var scenario = Scenario();

        await scenario.GivenAsync(RemovedBecauseOfMigration());
        (await scenario.Query<RoadSegmentRecord>()).Should().BeEmpty();

        await scenario.GivenAsync(Migrated());
        (await Load(scenario)).IsRemoved.Should().BeFalse();

        await scenario.GivenAsync(RemovedBecauseOfMigration());
        (await Load(scenario)).IsRemoved.Should().BeTrue();

        await scenario.GivenAsync(Migrated());
        (await Load(scenario)).IsRemoved.Should().BeFalse();
    }

    // The position is the sequence number of the event, which the scenario counts from 1. The first event finds no road
    // segment to flag, so it has no version.
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task EveryEventAddsAVersionOfTheRoadSegmentAsItLeftIt(bool prefetchBatches, bool sameBatch)
    {
        var scenario = Scenario(prefetchBatches);
        var id = new RoadSegmentId(1);
        var european = _testData.Segment1Added.EuropeanRoadNumbers.Single();

        await Given(scenario, sameBatch,
            RemovedBecauseOfMigration(),
            Migrated(),
            new RoadSegmentWasRemovedFromEuropeanRoad { RoadSegmentId = id, Number = european, Provenance = LaterProvenance },
            new RoadSegmentWasRemoved { RoadSegmentId = id, Provenance = LaterProvenance });

        var versions = await scenario.Query<RoadSegmentVersionRecord>(q => q.OrderBy(x => x.Position));
        versions.Select(x => (x.Position, x.Id, x.IsRemoved)).Should().Equal((2, 1, false), (3, 1, false), (4, 1, true));

        var migrated = versions[0];
        migrated.StatusId.Should().Be(_testData.Segment1Added.Status.Translation.Identifier);
        migrated.Geometry.SRID.Should().Be(3812);
        migrated.BoundingBoxMaximumX.Should().Be(migrated.Geometry.EnvelopeInternal.MaxX);
        migrated.Attributes.EuropeanRoadNumbers.Should().Equal(european.ToString());
        migrated.Attributes.StreetNameId.Should().NotBeEmpty();
        migrated.VersionTimestamp.Should().Be(Provenance.Timestamp.ToDateTimeOffset());

        // A version keeps what the road segment had then, whatever happens to it afterwards.
        versions[1].Attributes.EuropeanRoadNumbers.Should().BeEmpty();
        versions[1].VersionTimestamp.Should().Be(LaterProvenance.Timestamp.ToDateTimeOffset());
        versions[2].Attributes.ToJson().Should().Be((await Load(scenario)).Attributes.ToJson());
        versions.Should().OnlyContain(x => x.CreatedOnTimestamp == migrated.CreatedOnTimestamp);
    }

    private RoadSegmentWasRemovedBecauseOfMigration RemovedBecauseOfMigration()
    {
        return new RoadSegmentWasRemovedBecauseOfMigration
        {
            RoadSegmentId = new RoadSegmentId(1),
            Geometry = _testData.Segment1Added.Geometry,
            StartNodeId = new RoadNodeId(1),
            EndNodeId = new RoadNodeId(2),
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
        segment.Attributes.Morphology.Should().NotBeEmpty();
    }

    private static async Task<RoadSegmentRecord> Load(IntegrationV2ProjectionScenario scenario)
    {
        var segments = await scenario.Query<RoadSegmentRecord>();
        return segments.Should().ContainSingle().Subject;
    }
}
