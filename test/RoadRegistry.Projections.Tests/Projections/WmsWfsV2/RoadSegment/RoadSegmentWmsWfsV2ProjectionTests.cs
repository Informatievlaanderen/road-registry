namespace RoadRegistry.Projections.Tests.Projections.WmsWfsV2.RoadSegment;

using System.Linq;
using System.Threading.Tasks;
using AutoFixture;
using Be.Vlaanderen.Basisregisters.GrAr.Provenance;
using FluentAssertions;
using JasperFx.Events;
using Microsoft.EntityFrameworkCore;
using RoadRegistry.GradeJunction.Events.V2;
using RoadRegistry.GradeSeparatedJunction.Events.V1;
using RoadRegistry.GradeSeparatedJunction.Events.V2;
using RoadRegistry.Organization.Events.V2;
using RoadRegistry.Projections.Tests.Projections;
using RoadRegistry.Infrastructure.MartenDb.Projections;
using RoadRegistry.WmsWfsV2.Projections;
using RoadRegistry.WmsWfsV2.Schema.Records;
using RoadRegistry.RoadNode.Events.V1;
using RoadRegistry.RoadNode.Events.V2;
using RoadRegistry.RoadSegment.Events.V2;
using RoadRegistry.RoadSegment.ValueObjects;
using RoadRegistry.ScopedRoadNetwork.Events.V1;
using RoadRegistry.ScopedRoadNetwork.Events.V2;
using RoadRegistry.StreetName.Events.V2;
using RoadRegistry.Tests.AggregateTests;
using RoadSegmentV1 = RoadRegistry.RoadSegment.Events.V1;

public class RoadSegmentWmsWfsV2ProjectionTests
{
    private readonly RoadNetworkTestDataV2 _testData = new();

    private WmsWfsV2ProjectionScenario Scenario(bool prefetchBatches = true) =>
        new(new RoadSegmentWmsWfsV2Projection()) { PrefetchBatches = prefetchBatches };

    private ProvenanceData Provenance => new(_testData.Provenance);

    // The per-batch prefetch reads the road segment id off each event by property name. Nothing fails when it cannot:
    // the handlers fall back to querying per event, which is correct but costs a round trip per table per event - the
    // very thing the prefetch exists to remove. So the contract is asserted here instead of discovered in a log.
    [Fact]
    public void EveryHandledEventExposesItsRoadSegmentIdToThePrefetch()
    {
        var projection = new RoadSegmentWmsWfsV2Projection();

        var eventTypes = projection.Handlers
            .Select(handler => typeof(IEvent).IsAssignableFrom(handler.Message)
                ? handler.Message.GetGenericArguments().Single()
                : handler.Message)
            .ToArray();

        eventTypes.Should().NotBeEmpty();

        var unreadable = eventTypes
            .Where(eventType => RoadSegmentEventId.BuildAccessor(eventType) is null)
            .Select(eventType => eventType.FullName)
            .OrderBy(name => name)
            .ToArray();

        unreadable.Should().BeEmpty("every event this projection handles must expose a RoadSegmentId the prefetch can read");
    }

    [Fact]
    public void EnsureAllEventsAreHandledExactlyOnce()
    {
        // This projection handles all RoadSegment V1 + V2 events; everything else is excluded.
        var excludeEventTypes = new[]
        {
            typeof(global::RoadRegistry.GradeJunction.Events.V2.GradeJunctionWasAddedBecauseOfGradeSeparatedJunctionChange),
            typeof(global::RoadRegistry.GradeSeparatedJunction.Events.V2.GradeSeparatedJunctionWasChangedToGradeJunction),
            typeof(global::RoadRegistry.GradeJunction.Events.V2.GradeJunctionWasChangedToGradeSeparatedJunction),
            typeof(global::RoadRegistry.GradeSeparatedJunction.Events.V2.GradeSeparatedJunctionWasAddedBecauseOfGradeJunctionChange),
            // RoadNode V1
            typeof(ImportedRoadNode), typeof(RoadNodeAdded), typeof(RoadNodeModified), typeof(RoadNodeRemoved),
            // RoadNode V2
            typeof(RoadNodeWasAdded), typeof(RoadNodeTypeWasChanged), typeof(RoadNodeWasChanged),
            typeof(RoadNodeWasMigrated), typeof(RoadNodeWasRemoved), typeof(RoadNodeWasRemovedBecauseOfMigration), typeof(RoadNodeRemovalWasCorrectedBecauseOfMigration),
            // GradeJunction V2
            typeof(GradeJunctionWasAdded), typeof(GradeJunctionWasChanged), typeof(GradeJunctionGeometryWasChanged), typeof(GradeJunctionWasRemoved),
            // GradeSeparatedJunction V1
            typeof(ImportedGradeSeparatedJunction), typeof(GradeSeparatedJunctionAdded),
            typeof(GradeSeparatedJunctionModified), typeof(GradeSeparatedJunctionRemoved),
            typeof(GradeSeparatedJunctionGeometryModified),
            // GradeSeparatedJunction V2
            typeof(GradeSeparatedJunctionWasAdded), typeof(GradeSeparatedJunctionWasChanged), typeof(GradeSeparatedJunctionWasMigrated), typeof(GradeSeparatedJunctionGeometryWasChanged),
            typeof(GradeSeparatedJunctionWasRemoved), typeof(GradeSeparatedJunctionWasRemovedBecauseOfMigration),
            // Organization V2
            typeof(OrganizationWasImported), typeof(OrganizationWasCreated),
            typeof(OrganizationWasChanged), typeof(OrganizationWasRemoved),
            // StreetName V2
            typeof(StreetNameWasCreated), typeof(StreetNameWasChanged),
            typeof(StreetNameWasRemoved), typeof(StreetNameWasRenamed),
            // ScopedRoadNetwork
            typeof(RoadNetworkChangesAccepted),
            typeof(RoadNetworkWasChanged)
        };

        WmsWfsV2ProjectionEventCoverage.AssertHandledExactlyOnce(new RoadSegmentWmsWfsV2Projection(), excludeEventTypes);
    }

    [Fact]
    public async Task WhenAnEventIsRedelivered_ThenItIsSkippedBecauseOfTheProjectionStatePosition()
    {
        var scenario = Scenario();

        // Apply the add: the segment is written and the projection-state position advances to its sequence.
        await scenario.GivenAsync(_testData.Segment1Added);

        // Simulate an out-of-band edit; if the re-delivered event were re-applied it would rebuild (overwrite) it.
        await scenario.SeedAsync(async context =>
        {
            var segment = await context.RoadSegments.FindAsync(1);
            segment!.LBLSTATUS = "edited-marker";
        });

        // The Marten daemon re-delivers the same batch (same sequences) after a partial failure.
        await scenario.RedeliverLastBatchAsync();

        // The handler was skipped (sequence <= projection-state position), so the edit survives instead of a rebuild.
        var segment = await scenario.Find<RoadSegmentRecord>(1);
        Assert.Equal("edited-marker", segment!.LBLSTATUS);
    }

    [Fact]
    public async Task WhenRoadSegmentWasAdded_ThenSegmentStored()
    {
        var scenario = Scenario();

        await scenario.GivenAsync(_testData.Segment1Added);

        var segment = await scenario.Find<RoadSegmentRecord>(1);
        Assert.NotNull(segment);
        Assert.Equal(1, segment!.WS_OIDN);
        Assert.Equal(RoadSegmentStatusV2.Gerealiseerd.Translation.Identifier, segment.STATUS);
        Assert.Equal(1, segment.B_WK_OIDN); // start node
        Assert.Equal(2, segment.E_WK_OIDN); // end node
        Assert.NotNull(segment.GEOMETRIE);
        Assert.NotEqual(default, segment.CREATIE);
        Assert.NotEqual(default, segment.VERSIE);
    }

    [Fact]
    public async Task WhenRoadSegmentWasAdded_ThenGeometriesAreStoredAs2D()
    {
        var scenario = Scenario();

        await scenario.GivenAsync(_testData.Segment1Added);

        // The WMS/WFS target database must hold plain 2D geometries (no Z, no M), whatever the incoming geometry
        // carries.
        var segment = await scenario.Find<RoadSegmentRecord>(1);
        SqlServerGeometry.AssertIs2D(segment!.GEOMETRIE!);

        var derived = await scenario.Query<DerivedRoadSegmentRecord>(q => q.Where(x => x.WS_OIDN == 1));
        Assert.NotEmpty(derived);
        Assert.All(derived, row => SqlServerGeometry.AssertIs2D(row.GEOMETRIE!));
    }

    [Fact]
    public async Task WhenRoadSegmentIsRederivedFromItsStoredGeometry_ThenGeometriesAreStillStoredAs2D()
    {
        var scenario = Scenario();

        await scenario.GivenAsync(_testData.Segment1Added);

        // Every event after the add re-derives the flattened rows from the segment geometry as it comes back out of
        // the database, and EF hands that back with a Z and an M ordinate declared (see SqlServerGeometry). The
        // in-memory provider returns the instance that was written, so stand in for the round trip here.
        await scenario.SeedAsync(async context =>
        {
            var stored = await context.RoadSegments.FindAsync(1);
            stored!.GEOMETRIE = SqlServerGeometry.AsReadFromSqlServer(stored.GEOMETRIE!);
            // The replacement holds the same X/Y, so EF's geometry comparer sees no change and would drop it.
            context.Entry(stored).Property(x => x.GEOMETRIE).IsModified = true;
        });

        await scenario.GivenAsync(new RoadSegmentWasChanged
        {
            RoadSegmentId = new RoadSegmentId(1),
            Provenance = Provenance
        });

        // The segment's own column is not asserted here: it is only ever written from an event geometry, and this
        // event carries none, so EF leaves the stored value alone. The flattened rows are rewritten from it every time.
        var derived = await scenario.Query<DerivedRoadSegmentRecord>(q => q.Where(x => x.WS_OIDN == 1));
        Assert.NotEmpty(derived);
        Assert.All(derived, row => SqlServerGeometry.AssertIs2D(row.GEOMETRIE!));
    }

    [Fact]
    public async Task WhenRoadSegmentWasAdded_ThenDynamicAttributesBlobPopulated()
    {
        var scenario = Scenario();

        await scenario.GivenAsync(_testData.Segment1Added);

        var segment = await scenario.Find<RoadSegmentRecord>(1);
        Assert.NotNull(segment);
        var attrs = segment!.DynamicAttributes;
        Assert.NotEmpty(attrs.Morphology);
        Assert.NotEmpty(attrs.Category);
        Assert.NotEmpty(attrs.AccessRestriction);
        Assert.NotEmpty(attrs.SurfaceType);
        Assert.NotEmpty(attrs.MaintenanceAuthority);
        Assert.NotEmpty(attrs.StreetName);
    }

    [Fact]
    public async Task WhenRoadSegmentWasAdded_ThenDerivedRowsBuilt()
    {
        var scenario = Scenario();

        await scenario.GivenAsync(_testData.Segment1Added);

        var derived = await scenario.Query<DerivedRoadSegmentRecord>(q => q.Where(x => x.WS_OIDN == 1));
        Assert.NotEmpty(derived);
        Assert.All(derived, row => Assert.NotNull(row.GEOMETRIE));
    }

    [Fact]
    public async Task WhenRoadSegmentWasAdded_ThenEuropeanAndNationalRoadsStored()
    {
        var scenario = Scenario();

        // Segment1 carries exactly one European and one national road number.
        await scenario.GivenAsync(_testData.Segment1Added);

        Assert.Single(await scenario.Query<EuropeanRoadRecord>(q => q.Where(x => x.WS_OIDN == 1)));
        Assert.Single(await scenario.Query<NationalRoadRecord>(q => q.Where(x => x.WS_OIDN == 1)));
    }

    [Fact]
    public async Task WhenRoadSegmentWasChanged_ThenStatusAndGeometryKept()
    {
        var scenario = Scenario();

        await scenario.GivenAsync(_testData.Segment1Added);
        await scenario.GivenAsync(new RoadSegmentWasChanged
        {
            RoadSegmentId = new RoadSegmentId(1),
            Provenance = Provenance
        });

        var segment = await scenario.Find<RoadSegmentRecord>(1);
        Assert.Equal(_testData.Segment1Added.Status.Translation.Identifier, segment!.STATUS); // the status never travels on this event
        Assert.NotNull(segment.GEOMETRIE); // geometry not carried on this event, so it is kept
    }


    // Every status change the register supports, projected. Which shape a change has follows from the two statuses,
    // and each shape writes something different: connecting carries the road nodes the segment hooked onto,
    // disconnecting gives them up, and a change between two statuses outside the network leaves them alone.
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
    public async Task WhenTheStatusIsChanged_ThenTheSegmentTakesTheStatusOfThatTransition(string change)
    {
        var statusChange = RoadSegmentStatusChange.Parse(change);
        var scenario = Scenario();

        await scenario.GivenAsync(_testData.Segment1Added with { Status = statusChange.From });
        await scenario.GivenAsync(BuildStatusChangeEvent(statusChange));

        var segment = await scenario.Find<RoadSegmentRecord>(1);
        Assert.Equal(statusChange.To.Translation.Identifier, segment!.STATUS);
        Assert.Equal(statusChange.To.Translation.Name, segment.LBLSTATUS);
    }

    [Theory]
    [MemberData(nameof(AllStatusChanges))]
    public async Task WhenTheStatusIsChanged_ThenTheRoadNodesFollowTheShapeOfTheChange(string change)
    {
        var statusChange = RoadSegmentStatusChange.Parse(change);
        var scenario = Scenario();

        var added = _testData.Segment1Added with
        {
            Status = statusChange.From,
            StartNodeId = new RoadNodeId(1),
            EndNodeId = new RoadNodeId(2)
        };
        await scenario.GivenAsync(added);
        await scenario.GivenAsync(BuildStatusChangeEvent(statusChange));

        var segment = await scenario.Find<RoadSegmentRecord>(1);

        if (statusChange.Connects)
        {
            // Hooked into the network: the nodes it snapped onto are the ones the event carries.
            Assert.Equal(ConnectedStartNodeId.ToInt32(), segment!.B_WK_OIDN);
            Assert.Equal(ConnectedEndNodeId.ToInt32(), segment.E_WK_OIDN);
        }
        else if (statusChange.Disconnects)
        {
            // Come loose from the network: a segment outside it carries no road nodes at all.
            Assert.Null(segment!.B_WK_OIDN);
            Assert.Null(segment.E_WK_OIDN);
        }
        else
        {
            // Outside the network before and after, so whatever it carried is left exactly as it was.
            Assert.Equal(added.StartNodeId!.Value.ToInt32(), segment!.B_WK_OIDN);
            Assert.Equal(added.EndNodeId!.Value.ToInt32(), segment.E_WK_OIDN);
        }
    }

    // The event of a transition, built the way the domain builds it, so the table that maps a transition to its event
    // is exercised here too.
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

        return statusChange.BuildEvent(new RoadSegmentUnconnectedChangeData
        {
            RoadSegmentId = segment.RoadSegmentId,
            Provenance = Provenance
        });
    }

    private static readonly RoadNodeId ConnectedStartNodeId = new(100);
    private static readonly RoadNodeId ConnectedEndNodeId = new(200);

    // GAWR-7784: the run-once correction lets go of the street names a removed road segment kept. That must not bring
    // back a record of it.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhenTheStreetNamesOfARemovedRoadSegmentAreLetGo_ThenNoRecordComesBack(bool prefetchBatches)
    {
        var scenario = Scenario(prefetchBatches);

        await scenario.GivenAsync(_testData.Segment1Added);
        await scenario.GivenAsync(new RoadSegmentWasRemoved
        {
            RoadSegmentId = new RoadSegmentId(1),
            Provenance = Provenance
        });
        await scenario.GivenAsync(new RoadSegmentStreetNameWasUnlinked
        {
            RoadSegmentId = new RoadSegmentId(1),
            StreetNameId = _testData.Segment1Added.StreetNameId.Values.First().Value,
            StreetNameIdAttributeValues = new RoadSegmentDynamicAttributeValues<StreetNameLocalId>(StreetNameLocalId.NotApplicable, _testData.Segment1Added.Geometry),
            Provenance = Provenance
        });

        Assert.Null(await scenario.Find<RoadSegmentRecord>(1));
        Assert.Empty(await scenario.Query<DerivedRoadSegmentRecord>(q => q.Where(x => x.WS_OIDN == 1)));
    }

    [Fact]
    public async Task WhenRoadSegmentWasRemoved_ThenSegmentAndAllRelatedRowsDeleted()
    {
        var scenario = Scenario();

        await scenario.GivenAsync(_testData.Segment1Added);
        await scenario.GivenAsync(new RoadSegmentWasRemoved
        {
            RoadSegmentId = new RoadSegmentId(1),
            Provenance = Provenance
        });

        Assert.Null(await scenario.Find<RoadSegmentRecord>(1));
        Assert.Empty(await scenario.Query<DerivedRoadSegmentRecord>(q => q.Where(x => x.WS_OIDN == 1)));
        Assert.Empty(await scenario.Query<EuropeanRoadRecord>(q => q.Where(x => x.WS_OIDN == 1)));
        Assert.Empty(await scenario.Query<NationalRoadRecord>(q => q.Where(x => x.WS_OIDN == 1)));
    }

    // A road segment retired by a merger or a split is historized, not removed: the aggregate keeps it with status
    // gehistoreerd and without road nodes. Deleting the row here dropped road segments that are still part of the
    // registry - 1224598 on staging was gone from the WMS/WFS V2 view while the API still served it.
    [Fact]
    public async Task WhenRoadSegmentWasRetiredBecauseOfMerger_ThenSegmentIsHistorizedAndKept()
    {
        var scenario = Scenario();

        await scenario.GivenAsync(_testData.Segment1Added with { Status = RoadSegmentStatusV2.Gerealiseerd });
        await scenario.GivenAsync(new RoadSegmentWasRetiredBecauseOfMerger
        {
            RoadSegmentId = new RoadSegmentId(1),
            MergedRoadSegmentId = new RoadSegmentId(2),
            Provenance = Provenance
        });

        await AssertHistorizedAndKept(scenario);
    }

    [Fact]
    public async Task WhenRoadSegmentWasRetiredBecauseOfSplit_ThenSegmentIsHistorizedAndKept()
    {
        var scenario = Scenario();

        await scenario.GivenAsync(_testData.Segment1Added with { Status = RoadSegmentStatusV2.Gerealiseerd });
        await scenario.GivenAsync(new RoadSegmentWasRetiredBecauseOfSplit
        {
            RoadSegmentId = new RoadSegmentId(1),
            Provenance = Provenance
        });

        await AssertHistorizedAndKept(scenario);
    }

    private static async Task AssertHistorizedAndKept(WmsWfsV2ProjectionScenario scenario)
    {
        var segment = await scenario.Find<RoadSegmentRecord>(1);
        Assert.NotNull(segment);
        Assert.Equal(RoadSegmentStatusV2.Gehistoreerd.Translation.Identifier, segment.STATUS);
        Assert.Equal(RoadSegmentStatusV2.Gehistoreerd.Translation.Name, segment.LBLSTATUS);
        // Unhooked from the network, but the geometry and the attributes are what they were.
        Assert.Null(segment.B_WK_OIDN);
        Assert.Null(segment.E_WK_OIDN);
        Assert.NotNull(segment.GEOMETRIE);

        var derived = await scenario.Query<DerivedRoadSegmentRecord>(q => q.Where(x => x.WS_OIDN == 1));
        Assert.NotEmpty(derived);
        Assert.All(derived, x => Assert.Equal(RoadSegmentStatusV2.Gehistoreerd.Translation.Identifier, x.STATUS));
    }

    // OutlinedRoadSegmentRemoved says nothing about this road segment. In the old system it moved the segment to
    // another SqlStreamStore stream once its geometry stopped being outlined: the outlined variant went, the measured
    // road segment stayed. Removing the row on it deleted road segments that are still there.
    [Fact]
    public async Task WhenOutlinedRoadSegmentRemoved_ThenTheSegmentIsKept()
    {
        var scenario = Scenario();

        await scenario.GivenAsync(_testData.Segment1Added);
        await scenario.GivenAsync(new RoadSegmentV1.OutlinedRoadSegmentRemoved
        {
            RoadSegmentId = 1,
            Provenance = Provenance
        });

        Assert.NotNull(await scenario.Find<RoadSegmentRecord>(1));
    }

    // The projection applies a whole batch of events to one DbContext and saves once at the end, so anything written
    // earlier in the batch is still only in the change tracker. A lookup that queries the database will not see it.
    // Every test above splits its events over separate batches, which is why that never showed.

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhenRoadSegmentIsAddedAndRemovedInTheSameBatch_ThenTheDerivedRowsAreDeletedToo(bool prefetchBatches)
    {
        var scenario = Scenario(prefetchBatches);

        await scenario.GivenAsync(
            _testData.Segment1Added,
            new RoadSegmentWasRemoved
            {
                RoadSegmentId = new RoadSegmentId(1),
                Provenance = Provenance
            });

        Assert.Null(await scenario.Find<RoadSegmentRecord>(1));
        Assert.Empty(await scenario.Query<DerivedRoadSegmentRecord>(q => q.Where(x => x.WS_OIDN == 1)));
        Assert.Empty(await scenario.Query<EuropeanRoadRecord>(q => q.Where(x => x.WS_OIDN == 1)));
        Assert.Empty(await scenario.Query<NationalRoadRecord>(q => q.Where(x => x.WS_OIDN == 1)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhenRoadSegmentIsAddedAndModifiedInTheSameBatch_ThenTheDerivedRowsKeepTheAttributesTheEventDoesNotCarry(bool prefetchBatches)
    {
        var scenario = Scenario(prefetchBatches);

        // The change event carries nothing but the segment, so every attribute has to be kept as stored - including the
        // ones written by the add event earlier in this same batch.
        await scenario.GivenAsync(
            _testData.Segment1Added,
            new RoadSegmentWasChanged
            {
                RoadSegmentId = new RoadSegmentId(1),
                Provenance = Provenance
            });

        var derived = await scenario.Query<DerivedRoadSegmentRecord>(q => q.Where(x => x.WS_OIDN == 1));
        Assert.NotEmpty(derived);
        Assert.All(derived, row =>
        {
            Assert.NotNull(row.WEGCAT);
            Assert.NotNull(row.LBLWEGCAT);
            Assert.NotNull(row.MORF);
            Assert.NotNull(row.LBEHEER);
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhenRoadSegmentIsAddedAndModifiedInTheSameBatch_ThenTheDerivedRowsAreReplacedRatherThanAppended(bool prefetchBatches)
    {
        var scenario = Scenario(prefetchBatches);

        await scenario.GivenAsync(_testData.Segment1Added);
        var afterAdd = await scenario.Query<DerivedRoadSegmentRecord>(q => q.Where(x => x.WS_OIDN == 1));

        var other = Scenario(prefetchBatches);
        await other.GivenAsync(
            _testData.Segment1Added,
            new RoadSegmentWasChanged
            {
                RoadSegmentId = new RoadSegmentId(1),
                Provenance = Provenance
            });

        // A rebuild replaces the derived rows. WS_TEMPID is an identity column, so a delete that misses the rows added
        // earlier in the batch appends a second set instead of failing on the key.
        var afterModify = await other.Query<DerivedRoadSegmentRecord>(q => q.Where(x => x.WS_OIDN == 1));
        Assert.Equal(afterAdd.Count, afterModify.Count);
    }

    [Fact]
    public async Task WhenRoadSegmentWasAddedToEuropeanRoad_ThenRelationStoredAndRemovable()
    {
        var scenario = Scenario();
        var number = _testData.Fixture.Create<EuropeanRoadNumber>();

        await scenario.GivenAsync(new RoadSegmentWasAddedToEuropeanRoad
        {
            RoadSegmentId = new RoadSegmentId(5),
            Number = number,
            Provenance = Provenance
        });

        var rows = await scenario.Query<EuropeanRoadRecord>(q => q.Where(x => x.WS_OIDN == 5));
        Assert.Single(rows);
        Assert.Equal(number.ToString(), rows[0].EUNUMMER);

        await scenario.GivenAsync(new RoadSegmentWasRemovedFromEuropeanRoad
        {
            RoadSegmentId = new RoadSegmentId(5),
            Number = number,
            Provenance = Provenance
        });

        Assert.Empty(await scenario.Query<EuropeanRoadRecord>(q => q.Where(x => x.WS_OIDN == 5)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhenAddingSameEuropeanRoadTwice_ThenNotDuplicated(bool prefetchBatches)
    {
        var scenario = Scenario(prefetchBatches);
        var number = _testData.Fixture.Create<EuropeanRoadNumber>();

        await scenario.GivenAsync(new RoadSegmentWasAddedToEuropeanRoad
        {
            RoadSegmentId = new RoadSegmentId(5),
            Number = number,
            Provenance = Provenance
        });
        await scenario.GivenAsync(new RoadSegmentWasAddedToEuropeanRoad
        {
            RoadSegmentId = new RoadSegmentId(5),
            Number = number,
            Provenance = Provenance
        });

        Assert.Single(await scenario.Query<EuropeanRoadRecord>(q => q.Where(x => x.WS_OIDN == 5)));
    }

    [Fact]
    public async Task WhenRoadSegmentWasAdded_ThenDerivedRowsCarryRoadNumbers()
    {
        var scenario = Scenario();

        // Segment1 carries exactly one European and one national road number.
        await scenario.GivenAsync(_testData.Segment1Added);

        var derived = await scenario.Query<DerivedRoadSegmentRecord>(q => q.Where(x => x.WS_OIDN == 1));
        Assert.NotEmpty(derived);
        Assert.All(derived, row => Assert.False(string.IsNullOrEmpty(row.EUNUMMERS)));
        Assert.All(derived, row => Assert.False(string.IsNullOrEmpty(row.NWNUMMERS)));
    }

    [Fact]
    public async Task WhenSegmentHasMultipleEuropeanRoads_ThenDerivedEunummersIsSortedDistinctAggregate()
    {
        var scenario = Scenario();

        await scenario.GivenAsync(_testData.Segment1Added);
        // Add two more European roads to the same segment through the stand-alone events.
        await scenario.GivenAsync(new RoadSegmentWasAddedToEuropeanRoad
        {
            RoadSegmentId = new RoadSegmentId(1),
            Number = _testData.Fixture.Create<EuropeanRoadNumber>(),
            Provenance = Provenance
        });
        await scenario.GivenAsync(new RoadSegmentWasAddedToEuropeanRoad
        {
            RoadSegmentId = new RoadSegmentId(1),
            Number = _testData.Fixture.Create<EuropeanRoadNumber>(),
            Provenance = Provenance
        });

        // The derived rows must carry the sorted, distinct " / "-joined aggregate of the segment's EuropeanRoads.
        var expected = ExpectedAggregate((await scenario.Query<EuropeanRoadRecord>(q => q.Where(x => x.WS_OIDN == 1))).Select(x => x.EUNUMMER));

        var derived = await scenario.Query<DerivedRoadSegmentRecord>(q => q.Where(x => x.WS_OIDN == 1));
        Assert.NotEmpty(derived);
        Assert.All(derived, row => Assert.Equal(expected, row.EUNUMMERS));
    }

    [Fact]
    public async Task WhenEuropeanRoadRemoved_ThenDerivedEunummersUpdated()
    {
        var scenario = Scenario();
        var number = _testData.Fixture.Create<EuropeanRoadNumber>();

        await scenario.GivenAsync(_testData.Segment1Added);
        await scenario.GivenAsync(new RoadSegmentWasAddedToEuropeanRoad
        {
            RoadSegmentId = new RoadSegmentId(1),
            Number = number,
            Provenance = Provenance
        });
        await scenario.GivenAsync(new RoadSegmentWasRemovedFromEuropeanRoad
        {
            RoadSegmentId = new RoadSegmentId(1),
            Number = number,
            Provenance = Provenance
        });

        var expected = ExpectedAggregate((await scenario.Query<EuropeanRoadRecord>(q => q.Where(x => x.WS_OIDN == 1))).Select(x => x.EUNUMMER));

        var derived = await scenario.Query<DerivedRoadSegmentRecord>(q => q.Where(x => x.WS_OIDN == 1));
        Assert.All(derived, row => Assert.Equal(expected, row.EUNUMMERS));
    }

    // Mirrors the projection's aggregation: distinct, alphabetically sorted, " / "-joined, null when empty.
    private static string? ExpectedAggregate(System.Collections.Generic.IEnumerable<string?> numbers)
    {
        var list = numbers.Where(x => !string.IsNullOrEmpty(x)).Distinct().OrderBy(x => x, System.StringComparer.Ordinal).ToList();
        return list.Count > 0 ? string.Join(" / ", list) : null;
    }

    // The created-event shortcut did more than insert: it also skipped the deletes that make a rewrite clean, so a
    // replay would collide on the primary key and leave the previous derived rows behind. A replay from before the
    // projection-state position - a recovery, a rebuild - is exactly when the event arrives a second time, which is
    // what this applies. Distinct from the re-delivery test beside it: that one replays the same sequence numbers and
    // only exercises the position guard.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhenRoadSegmentWasAddedTwice_ThenOneRowAndNoDuplicatedDerivedRows(bool prefetchBatches)
    {
        var scenario = Scenario(prefetchBatches);

        await scenario.GivenAsync(_testData.Segment1Added);
        var derivedAfterFirst = await scenario.Query<DerivedRoadSegmentRecord>(q => q.Where(x => x.WS_OIDN == 1));
        Assert.NotEmpty(derivedAfterFirst);

        await scenario.GivenAsync(_testData.Segment1Added);

        var segment = await scenario.Find<RoadSegmentRecord>(1);
        Assert.NotNull(segment);

        var derivedAfterSecond = await scenario.Query<DerivedRoadSegmentRecord>(q => q.Where(x => x.WS_OIDN == 1));
        Assert.Equal(derivedAfterFirst.Count, derivedAfterSecond.Count);
    }
}
