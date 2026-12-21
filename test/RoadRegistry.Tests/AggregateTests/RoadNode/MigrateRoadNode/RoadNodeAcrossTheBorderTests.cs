namespace RoadRegistry.Tests.AggregateTests.RoadNode.MigrateRoadNode;

using AutoFixture;
using FluentAssertions;
using NetTopologySuite.Geometries;
using RoadRegistry.Extensions;
using RoadRegistry.RoadNetwork.Schema;
using RoadRegistry.RoadNode.Changes;
using RoadRegistry.RoadNode.Events.V2;
using RoadRegistry.RoadSegment.Changes;
using RoadRegistry.RoadSegment.ValueObjects;
using RoadRegistry.ScopedRoadNetwork;
using RoadRegistry.ScopedRoadNetwork.ValueObjects;
using RoadRegistry.Tests.AggregateTests.Framework;
using RoadRegistry.ValueObjects;
using RoadNode = RoadRegistry.RoadNode.RoadNode;
using RoadSegment = RoadRegistry.RoadSegment.RoadSegment;

// The buurgemeente story where nothing is merged across the border (see NeighbourMergeTests and
// RemovalCorrectionTests for those). One of the roads of gemeente A crosses the border and ends at a road node in
// gemeente B. The upload of A removes that road.
//
//          gemeente A          |          gemeente B
//                              |            o north
//                              |            | ws-500
//   o west ------ o inside ----|----------- o across ------ o east
//        ws-100        ws-200 (crosses)     |      ws-300
//                              |            | ws-400
//                              |            o south
//
// What becomes of the road node across the border depends on three things, and every combination is here:
// - whether the uploader left it in the upload or removed it. Left in, the feature compare sends nothing for it: it
//   lies outside the contour and no road of the upload runs to it any more. Removed, the removal is sent.
// - whether roads of gemeente B still run to it (it was an echte knoop) or the road that is removed was its only one
//   (an eindknoop).
// - whether it is collected already, which it is when gemeente B uploaded first.
public class RoadNodeAcrossTheBorderTests : RoadNetworkTestBase
{
    private static readonly Coordinate West = new(0, 0);
    private static readonly Coordinate Inside = new(50, 0);
    private static readonly Coordinate Across = new(120, 0);
    private static readonly Coordinate East = new(200, 0);
    private static readonly Coordinate South = new(120, -80);
    private static readonly Coordinate North = new(120, 80);

    private static readonly RoadNodeId WestNodeId = new(1);
    private static readonly RoadNodeId InsideNodeId = new(2);
    private static readonly RoadNodeId AcrossNodeId = new(3);
    private static readonly RoadNodeId EastNodeId = new(4);
    private static readonly RoadNodeId SouthNodeId = new(5);
    private static readonly RoadNodeId NorthNodeId = new(6);

    private static readonly RoadSegmentId InsideSegmentId = new(100);
    private static readonly RoadSegmentId CrossingSegmentId = new(200);
    private static readonly RoadSegmentId EastSegmentId = new(300);
    private static readonly RoadSegmentId SouthSegmentId = new(400);
    private static readonly RoadSegmentId NorthSegmentId = new(500);

    private const int NoRoads = 0;
    private const int TwoRoads = 2;
    private const int ThreeRoads = 3;

    // ---------------------------------------------------------------------------------------------------------
    // The road node is not collected yet: gemeente A uploads first.
    // ---------------------------------------------------------------------------------------------------------

    // The flow that was asked for. The road is removed, and the road node is not touched: no event at all, and still
    // a road node for the upload of gemeente B to collect.
    [Fact]
    public void GivenNotCollected_WhenLeftInTheUploadWithRoadsOfTheNeighbour_ThenTheRoadNodeIsLeftUncollected()
    {
        var roadNetwork = BuildUncollectedRoadNetwork(ThreeRoads);

        var result = roadNetwork.Migrate(UploadOfGemeenteA(RoadNodeAcrossTheBorder.LeftOut), null, IdGenerator());

        result.Problems.Select(x => x.Reason).Should().BeEmpty();
        roadNetwork.RoadSegments[CrossingSegmentId].IsRemoved.Should().BeTrue();

        var acrossNode = roadNetwork.RoadNodes[AcrossNodeId];
        acrossNode.IsRemoved.Should().BeFalse();
        acrossNode.GetChanges().Should().BeEmpty();
        acrossNode.HasMigrated().Should().BeFalse();

        // The road node the removed road ran from is the upload's own: it is collected, and one road is left at it.
        roadNetwork.RoadNodes[InsideNodeId].Type.Should().Be(RoadNodeTypeV2.Eindknoop);
    }

    // The closing step of that flow: gemeente B uploads and collects the road node, together with its three roads.
    [Fact]
    public void GivenNotCollected_WhenLeftInTheUploadWithRoadsOfTheNeighbour_ThenTheNeighbourCollectsItAfterwards()
    {
        var roadNetwork = BuildUncollectedRoadNetwork(ThreeRoads);
        roadNetwork.Migrate(UploadOfGemeenteA(RoadNodeAcrossTheBorder.LeftOut), null, IdGenerator())
            .Problems.Select(x => x.Reason).Should().BeEmpty();
        roadNetwork.WithoutChanges();

        var result = roadNetwork.Migrate(UploadOfGemeenteB(ThreeRoads, withTheCrossingRoad: false), null, IdGenerator());

        result.Problems.Select(x => x.Reason).Should().BeEmpty();

        var acrossNode = roadNetwork.RoadNodes[AcrossNodeId];
        acrossNode.GetChanges().Should().ContainSingle(x => x is RoadNodeWasMigrated);
        acrossNode.Type.Should().Be(RoadNodeTypeV2.EchteKnoop);
    }

    // With two roads of gemeente B left at it, the road node is no longer needed once the crossing road is gone. The
    // upload of gemeente B delivers its two roads as one and removes the road node, which it can: nothing was done
    // to it in the meantime.
    [Fact]
    public void GivenNotCollected_WhenLeftInTheUploadWithTwoRoadsOfTheNeighbour_ThenTheNeighbourCanMergeItAwayAfterwards()
    {
        var roadNetwork = BuildUncollectedRoadNetwork(TwoRoads);
        roadNetwork.Migrate(UploadOfGemeenteA(RoadNodeAcrossTheBorder.LeftOut), null, IdGenerator())
            .Problems.Select(x => x.Reason).Should().BeEmpty();
        roadNetwork.RoadNodes[AcrossNodeId].GetChanges().Should().BeEmpty();
        roadNetwork.WithoutChanges();

        var result = roadNetwork.Migrate(UploadOfGemeenteBThatMergesItsTwoRoads(), null, IdGenerator());

        result.Problems.Select(x => x.Reason).Should().BeEmpty();
        roadNetwork.RoadNodes[AcrossNodeId].IsRemoved.Should().BeTrue();
        roadNetwork.RoadSegments[SouthSegmentId].IsRemoved.Should().BeTrue();
        roadNetwork.RoadSegments[EastSegmentId].GetNodeIds().Should().BeEquivalentTo([SouthNodeId, EastNodeId]);
    }

    // The uploader only sees the roads of gemeente B as integration data, so removing the road node looks harmless.
    // It is not: those roads would be left pointing at a road node that is gone.
    [Fact]
    public void GivenNotCollected_WhenRemovedWithRoadsOfTheNeighbour_ThenTheUploadIsRefused()
    {
        var roadNetwork = BuildUncollectedRoadNetwork(ThreeRoads);

        var result = roadNetwork.Migrate(UploadOfGemeenteA(RoadNodeAcrossTheBorder.Removed), null, IdGenerator());

        // One for each of the three roads of gemeente B: they all start at the road node.
        result.Problems.Select(x => x.Reason).Should().BeEquivalentTo(
            ["RoadSegmentStartNodeMissing", "RoadSegmentStartNodeMissing", "RoadSegmentStartNodeMissing"]);
    }

    // No road of gemeente B runs to the road node, so removing the crossing road leaves it without any. Nobody will
    // ever collect it - a road node without a road is in no extract - so it is the uploader's to remove.
    [Fact]
    public void GivenNotCollected_WhenLeftInTheUploadWithoutAnyRoad_ThenTheUploadIsRefused()
    {
        var roadNetwork = BuildUncollectedRoadNetwork(NoRoads);

        var result = roadNetwork.Migrate(UploadOfGemeenteA(RoadNodeAcrossTheBorder.LeftOut), null, IdGenerator());

        result.Problems.Select(x => x.Reason).Should().BeEquivalentTo(["RoadNodeNotConnectedToAnySegment"]);
    }

    [Fact]
    public void GivenNotCollected_WhenRemovedWithoutAnyRoad_ThenTheRoadAndTheRoadNodeAreRemoved()
    {
        var roadNetwork = BuildUncollectedRoadNetwork(NoRoads);

        var result = roadNetwork.Migrate(UploadOfGemeenteA(RoadNodeAcrossTheBorder.Removed), null, IdGenerator());

        result.Problems.Select(x => x.Reason).Should().BeEmpty();
        roadNetwork.RoadSegments[CrossingSegmentId].IsRemoved.Should().BeTrue();
        roadNetwork.RoadNodes[AcrossNodeId].IsRemoved.Should().BeTrue();
    }

    // ---------------------------------------------------------------------------------------------------------
    // The road node is collected already: gemeente B uploaded first, and collected the crossing road along with it
    // because that road is in its extract as well.
    // ---------------------------------------------------------------------------------------------------------

    // Three roads are left at it, so it stays the echte knoop it was and nothing is recorded for it.
    [Fact]
    public void GivenCollected_WhenLeftInTheUploadWithRoadsOfTheNeighbour_ThenTheRoadNodeStaysAsItIs()
    {
        var roadNetwork = BuildRoadNetworkCollectedByGemeenteB(ThreeRoads);
        roadNetwork.RoadNodes[AcrossNodeId].Type.Should().Be(RoadNodeTypeV2.EchteKnoop);

        var result = roadNetwork.Migrate(UploadOfGemeenteA(RoadNodeAcrossTheBorder.LeftOut), null, IdGenerator());

        result.Problems.Select(x => x.Reason).Should().BeEmpty();
        roadNetwork.RoadSegments[CrossingSegmentId].IsRemoved.Should().BeTrue();

        var acrossNode = roadNetwork.RoadNodes[AcrossNodeId];
        acrossNode.IsRemoved.Should().BeFalse();
        acrossNode.GetChanges().Should().BeEmpty();
        acrossNode.Type.Should().Be(RoadNodeTypeV2.EchteKnoop);
    }

    // Two roads are left at it. A collected road node follows the rules of any other: it is no longer needed between
    // two roads, so an inwinning merges them and the road node goes.
    [Fact]
    public void GivenCollected_WhenLeftInTheUploadWithTwoRoadsOfTheNeighbour_ThenTheTwoRoadsAreMerged()
    {
        var roadNetwork = BuildRoadNetworkCollectedByGemeenteB(TwoRoads);
        roadNetwork.RoadNodes[AcrossNodeId].Type.Should().Be(RoadNodeTypeV2.EchteKnoop);

        var result = roadNetwork.Migrate(UploadOfGemeenteA(RoadNodeAcrossTheBorder.LeftOut), null, IdGenerator());

        result.Problems.Select(x => x.Reason).Should().BeEmpty();
        roadNetwork.RoadSegments[CrossingSegmentId].IsRemoved.Should().BeTrue();
        roadNetwork.RoadNodes[AcrossNodeId].IsRemoved.Should().BeTrue();
        roadNetwork.RoadSegments[EastSegmentId].MergedRoadSegmentId.Should().NotBeNull();
        roadNetwork.RoadSegments[SouthSegmentId].MergedRoadSegmentId.Should().Be(roadNetwork.RoadSegments[EastSegmentId].MergedRoadSegmentId);
    }

    // The same refusal as for a road node that is not collected yet, and here it matters more: no later upload would
    // bring the road node back, gemeente B is done.
    [Fact]
    public void GivenCollected_WhenRemovedWithRoadsOfTheNeighbour_ThenTheUploadIsRefused()
    {
        var roadNetwork = BuildRoadNetworkCollectedByGemeenteB(ThreeRoads);

        var result = roadNetwork.Migrate(UploadOfGemeenteA(RoadNodeAcrossTheBorder.Removed), null, IdGenerator());

        result.Problems.Select(x => x.Reason).Should().BeEquivalentTo(
            ["RoadSegmentStartNodeMissing", "RoadSegmentStartNodeMissing", "RoadSegmentStartNodeMissing"]);
    }

    [Fact]
    public void GivenCollected_WhenLeftInTheUploadWithoutAnyRoad_ThenTheUploadIsRefused()
    {
        var roadNetwork = BuildRoadNetworkCollectedByGemeenteB(NoRoads);
        roadNetwork.RoadNodes[AcrossNodeId].Type.Should().Be(RoadNodeTypeV2.Eindknoop);

        var result = roadNetwork.Migrate(UploadOfGemeenteA(RoadNodeAcrossTheBorder.LeftOut), null, IdGenerator());

        result.Problems.Select(x => x.Reason).Should().BeEquivalentTo(["RoadNodeNotConnectedToAnySegment"]);
    }

    [Fact]
    public void GivenCollected_WhenRemovedWithoutAnyRoad_ThenTheRoadAndTheRoadNodeAreRemoved()
    {
        var roadNetwork = BuildRoadNetworkCollectedByGemeenteB(NoRoads);

        var result = roadNetwork.Migrate(UploadOfGemeenteA(RoadNodeAcrossTheBorder.Removed), null, IdGenerator());

        result.Problems.Select(x => x.Reason).Should().BeEmpty();
        roadNetwork.RoadSegments[CrossingSegmentId].IsRemoved.Should().BeTrue();
        roadNetwork.RoadNodes[AcrossNodeId].IsRemoved.Should().BeTrue();
    }

    // ---------------------------------------------------------------------------------------------------------
    // The road node is in the upload of gemeente A after all.
    // ---------------------------------------------------------------------------------------------------------

    // As long as the crossing road is kept, the road node across the border comes along with it and is collected by
    // gemeente A. Lying across the border is not enough to leave it out.
    [Fact]
    public void WhenTheCrossingRoadIsKept_ThenGemeenteACollectsTheRoadNode()
    {
        var roadNetwork = BuildUncollectedRoadNetwork(ThreeRoads);

        var result = roadNetwork.Migrate(UploadOfGemeenteAThatKeepsTheCrossingRoad(), null, IdGenerator());

        result.Problems.Select(x => x.Reason).Should().BeEmpty();
        roadNetwork.RoadNodes[AcrossNodeId].GetChanges().Should().SatisfyRespectively(
            first => first.Should().BeOfType<RoadNodeWasMigrated>(),
            second => second.Should().BeOfType<RoadNodeTypeWasChanged>()
                .Which.Type.Should().Be(RoadNodeTypeV2.EchteKnoop));
    }

    [Fact]
    public void WhenTheCrossingRoadIsKept_ThenTheNeighbourFindsTheRoadNodeAlreadyCollected()
    {
        var roadNetwork = BuildUncollectedRoadNetwork(ThreeRoads);
        roadNetwork.Migrate(UploadOfGemeenteAThatKeepsTheCrossingRoad(), null, IdGenerator())
            .Problems.Select(x => x.Reason).Should().BeEmpty();
        roadNetwork.WithoutChanges();

        var result = roadNetwork.Migrate(UploadOfGemeenteB(ThreeRoads, withTheCrossingRoad: true), null, IdGenerator());

        result.Problems.Select(x => x.Reason).Should().BeEmpty();
        roadNetwork.RoadNodes[AcrossNodeId].GetChanges().Should().NotContain(x => x is RoadNodeWasMigrated);
        roadNetwork.RoadNodes[AcrossNodeId].Type.Should().Be(RoadNodeTypeV2.EchteKnoop);
    }

    // What an upload from before the feature compare left the road node out did: it removed the crossing road and
    // collected the road node of gemeente B all the same. That is on record for the municipalities collected so far,
    // and the upload of gemeente B has to cope with it - here by merging its two roads and removing the road node.
    [Fact]
    public void GivenCollectedByGemeenteAWhileRemovingTheCrossingRoad_ThenTheNeighbourCanMergeTheRoadNodeAway()
    {
        var roadNetwork = BuildUncollectedRoadNetwork(TwoRoads);
        roadNetwork.Migrate(UploadOfGemeenteA(RoadNodeAcrossTheBorder.Collected), null, IdGenerator())
            .Problems.Select(x => x.Reason).Should().BeEmpty();
        roadNetwork.RoadNodes[AcrossNodeId].Type.Should().Be(RoadNodeTypeV2.Validatieknoop);
        roadNetwork.WithoutChanges();

        var result = roadNetwork.Migrate(UploadOfGemeenteBThatMergesItsTwoRoads(), null, IdGenerator());

        result.Problems.Select(x => x.Reason).Should().BeEmpty();
        roadNetwork.RoadNodes[AcrossNodeId].IsRemoved.Should().BeTrue();
        roadNetwork.RoadSegments[SouthSegmentId].IsRemoved.Should().BeTrue();
        roadNetwork.RoadSegments[EastSegmentId].GetNodeIds().Should().BeEquivalentTo([SouthNodeId, EastNodeId]);
    }

    // ---------------------------------------------------------------------------------------------------------

    private enum RoadNodeAcrossTheBorder
    {
        // Left in the upload by the uploader, and left out of the changes by the feature compare.
        LeftOut,

        // Removed from the upload by the uploader.
        Removed,

        // Sent as a road node to collect: what the feature compare did before it left the road node out.
        Collected
    }

    // Both gemeenten as they are before either of them uploaded: nothing collected.
    private ScopedRoadNetwork BuildUncollectedRoadNetwork(int roadsOfGemeenteB)
    {
        var roadNodes = new List<RoadNode>
        {
            RoadNode.CreateForMigration(WestNodeId, Node(West)),
            RoadNode.CreateForMigration(InsideNodeId, Node(Inside)),
            RoadNode.CreateForMigration(AcrossNodeId, Node(Across))
        };
        var roadSegments = new List<RoadSegment>
        {
            UncollectedRoad(InsideSegmentId, West, Inside, WestNodeId, InsideNodeId),
            UncollectedRoad(CrossingSegmentId, Inside, Across, InsideNodeId, AcrossNodeId)
        };

        foreach (var (roadSegmentId, roadNodeId, coordinate) in RoadsOfGemeenteB(roadsOfGemeenteB))
        {
            roadNodes.Add(RoadNode.CreateForMigration(roadNodeId, Node(coordinate)));
            roadSegments.Add(UncollectedRoad(roadSegmentId, Across, coordinate, AcrossNodeId, roadNodeId));
        }

        return new ScopedRoadNetwork(Fixture.Create<ScopedRoadNetworkId>(), roadNodes, roadSegments).WithoutChanges();
    }

    private ScopedRoadNetwork BuildRoadNetworkCollectedByGemeenteB(int roadsOfGemeenteB)
    {
        var roadNetwork = BuildUncollectedRoadNetwork(roadsOfGemeenteB);

        roadNetwork.Migrate(UploadOfGemeenteB(roadsOfGemeenteB, withTheCrossingRoad: true), null, IdGenerator())
            .Problems.Select(x => x.Reason).Should().BeEmpty();
        roadNetwork.RoadNodes[AcrossNodeId].HasMigrated().Should().BeTrue();

        return roadNetwork.WithoutChanges();
    }

    // The roads of gemeente B that meet at the road node across the border, each with the road node at its far end.
    private static (RoadSegmentId RoadSegmentId, RoadNodeId RoadNodeId, Coordinate Coordinate)[] RoadsOfGemeenteB(int count)
    {
        return new[]
        {
            (EastSegmentId, EastNodeId, East),
            (SouthSegmentId, SouthNodeId, South),
            (NorthSegmentId, NorthNodeId, North)
        }.Take(count).ToArray();
    }

    private static RoadSegment UncollectedRoad(RoadSegmentId id, Coordinate from, Coordinate to, RoadNodeId startNodeId, RoadNodeId endNodeId)
    {
        return RoadSegment.CreateForMigration(id, Line(from, to).ToRoadSegmentGeometry(), RoadSegmentStatusV2.Gerealiseerd, startNodeId, endNodeId);
    }

    // Gemeente A: its own road and road nodes, and the removal of the road that crosses the border.
    private RoadNetworkChanges UploadOfGemeenteA(RoadNodeAcrossTheBorder roadNodeAcrossTheBorder)
    {
        var changes = Upload(
            roadNodeAcrossTheBorder == RoadNodeAcrossTheBorder.Collected
                ? [(WestNodeId, West), (InsideNodeId, Inside), (AcrossNodeId, Across)]
                : [(WestNodeId, West), (InsideNodeId, Inside)],
            [(InsideSegmentId, [West, Inside])]);

        changes = changes.Add(new RemoveRoadSegmentChange { RoadSegmentId = CrossingSegmentId });

        if (roadNodeAcrossTheBorder == RoadNodeAcrossTheBorder.Removed)
        {
            changes = changes.Add(new RemoveRoadNodeChange { RoadNodeId = AcrossNodeId });
        }

        return changes;
    }

    private RoadNetworkChanges UploadOfGemeenteAThatKeepsTheCrossingRoad()
    {
        return Upload(
            [(WestNodeId, West), (InsideNodeId, Inside), (AcrossNodeId, Across)],
            [(InsideSegmentId, [West, Inside]), (CrossingSegmentId, [Inside, Across])]);
    }

    // Gemeente B: the road node on its side of the border and its roads that meet there. The crossing road touches
    // gemeente B as well, so as long as it is there it is in this upload too, with the road node it comes from.
    private RoadNetworkChanges UploadOfGemeenteB(int roadsOfGemeenteB, bool withTheCrossingRoad)
    {
        var roadNodes = new List<(RoadNodeId, Coordinate)> { (AcrossNodeId, Across) };
        var roadSegments = new List<(RoadSegmentId, Coordinate[])>();

        if (withTheCrossingRoad)
        {
            roadNodes.Add((InsideNodeId, Inside));
            roadSegments.Add((CrossingSegmentId, [Inside, Across]));
        }

        foreach (var (roadSegmentId, roadNodeId, coordinate) in RoadsOfGemeenteB(roadsOfGemeenteB))
        {
            roadNodes.Add((roadNodeId, coordinate));
            roadSegments.Add((roadSegmentId, [Across, coordinate]));
        }

        return Upload(roadNodes.ToArray(), roadSegments.ToArray());
    }

    // Gemeente B once the crossing road is gone and two of its roads are left at the road node: the feature compare
    // delivers them as one road, drawn through where the road node was, and removes the road node.
    private RoadNetworkChanges UploadOfGemeenteBThatMergesItsTwoRoads()
    {
        return Upload(
                [(EastNodeId, East), (SouthNodeId, South)],
                [(EastSegmentId, [South, Across, East])])
            .Add(new RemoveRoadSegmentChange { RoadSegmentId = SouthSegmentId })
            .Add(new RemoveRoadNodeChange { RoadNodeId = AcrossNodeId });
    }

    private RoadNetworkChanges Upload(
        (RoadNodeId Id, Coordinate Coordinate)[] roadNodes,
        (RoadSegmentId Id, Coordinate[] Coordinates)[] roadSegments)
    {
        var changes = RoadNetworkChanges.Start().WithProvenance(new FakeProvenance());

        foreach (var (roadNodeId, coordinate) in roadNodes)
        {
            changes = changes.Add(new ModifyRoadNodeChange
            {
                RoadNodeId = roadNodeId,
                Geometry = Node(coordinate),
                Grensknoop = false
            });
        }

        foreach (var (roadSegmentId, coordinates) in roadSegments)
        {
            var geometry = Line(coordinates);

            changes = changes.Add(new ModifyRoadSegmentChange
            {
                RoadSegmentIdReference = new RoadSegmentIdReference(roadSegmentId),
                Geometry = geometry.ToRoadSegmentGeometry(),
                GeometryDrawMethod = RoadSegmentGeometryDrawMethodV2.Ingemeten,
                Status = RoadSegmentStatusV2.Gerealiseerd,
                AccessRestriction = Attribute<RoadSegmentAccessRestrictionV2>(geometry),
                Category = Attribute<RoadSegmentCategoryV2>(geometry),
                Morphology = Attribute<RoadSegmentMorphologyV2>(geometry),
                StreetNameId = Attribute<StreetNameLocalId>(geometry),
                MaintenanceAuthorityId = Attribute<OrganizationId>(geometry),
                SurfaceType = Attribute<RoadSegmentSurfaceTypeV2>(geometry),
                CarTrafficDirection = Attribute<RoadSegmentTrafficDirection>(geometry),
                BikeTrafficDirection = Attribute<RoadSegmentTrafficDirection>(geometry),
                PedestrianTrafficDirection = Attribute<RoadSegmentPedestrianTrafficDirection>(geometry)
            });
        }

        return changes;
    }

    private RoadSegmentDynamicAttributeValues<T> Attribute<T>(MultiLineString geometry)
    {
        return new RoadSegmentDynamicAttributeValues<T>()
            .Add(Fixture.Create<T>(), RoadSegmentGeometry.Create(geometry));
    }

    private static MultiLineString Line(params Coordinate[] coordinates)
    {
        return new MultiLineString([new LineString(coordinates)])
        {
            SRID = WellknownSrids.Lambert08
        };
    }

    private static RoadNodeGeometry Node(Coordinate coordinate)
    {
        return new Point(coordinate) { SRID = WellknownSrids.Lambert08 }.ToRoadNodeGeometry();
    }

    private static InMemoryRoadNetworkIdGenerator IdGenerator()
    {
        return new InMemoryRoadNetworkIdGenerator(initialValue: 1000);
    }
}
