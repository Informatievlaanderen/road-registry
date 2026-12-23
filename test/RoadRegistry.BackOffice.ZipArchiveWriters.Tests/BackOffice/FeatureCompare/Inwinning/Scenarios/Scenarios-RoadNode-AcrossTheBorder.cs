namespace RoadRegistry.BackOffice.ZipArchiveWriters.Tests.BackOffice.FeatureCompare.Inwinning.Scenarios;

using FluentAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.IO;
using NetTopologySuite.Geometries;
using RoadRegistry.Editor.Schema.Extensions;
using RoadRegistry.Extensions;
using RoadRegistry.Extracts;
using RoadRegistry.Extracts.FeatureCompare.Inwinning;
using RoadRegistry.RoadNode.Changes;
using RoadRegistry.RoadSegment.Changes;
using RoadRegistry.Tests.BackOffice;
using RoadRegistry.Tests.BackOffice.Extracts.Inwinning;
using Xunit.Abstractions;
using Point = NetTopologySuite.Geometries.Point;

// The buurgemeente story as the feature compare sees it. Gemeente A is being collected; one of its roads crosses the
// border and ends at a road node in gemeente B. The extract of A holds that road and both its road nodes, the roads
// of B that meet at the road node across the border are only there as integration data.
//
//            gemeente A (the inwinning contour)   |   gemeente B
//                                                 |
//   o west -------- o inside ---------------------|-- o across -------- o east
//        ws-1              ws-2 (crosses)         |   |      ws-3 (integration)
//                                                 |   | ws-4 (integration)
//                                                 |   o south
//
// The uploader removes ws-2. The road node across the border is not an eindknoop - the roads of B still meet there -
// so it is left where it is. That road node lies outside the contour and no road of the upload runs to it any more,
// so it is not this upload's to collect and no change is sent for it. The upload of gemeente B collects it.
//
// Whether the roads of B meet there is not something the feature compare weighs: it leaves the road node out when it
// is left in the upload and sends its removal when the uploader removed it, and it is the road network that says
// whether what is left behind holds together (see RoadNodeAcrossTheBorderTests).
public class RoadNodeAcrossTheBorderScenarios : FeatureCompareTranslatorScenariosBase
{
    private const int BorderX = 650100;

    private static readonly Point West = At(650000, 650000);
    private static readonly Point Inside = At(650050, 650000);
    private static readonly Point Across = At(650120, 650000);
    private static readonly Point East = At(650200, 650000);
    private static readonly Point South = At(650120, 649920);

    private const int WestNodeId = 1;
    private const int InsideNodeId = 2;
    private const int AcrossNodeId = 3;
    private const int EastNodeId = 4;
    private const int SouthNodeId = 5;

    private const int InsideSegmentId = 1;
    private const int CrossingSegmentId = 2;
    private const int EastSegmentId = 3;
    private const int SouthSegmentId = 4;

    public RoadNodeAcrossTheBorderScenarios(ITestOutputHelper testOutputHelper, ILogger<ZipArchiveFeatureCompareTranslator> logger)
        : base(testOutputHelper, logger)
    {
    }

    [Fact]
    public async Task WhenTheRoadCrossingTheBorderIsRemoved_ThenTheRoadIsRemoved()
    {
        var zipArchive = BuildArchive(change => change.DataSet.RemoveRoadSegment(CrossingSegmentId));

        var changes = await TranslateSucceeds(zipArchive);

        changes.OfType<RemoveRoadSegmentChange>().Should().ContainSingle()
            .Which.RoadSegmentId.Should().Be(new RoadSegmentId(CrossingSegmentId));
    }

    // The road node is left in the upload. Nothing at all is sent for it: not as collected, not as added, not as
    // removed.
    [Fact]
    public async Task WhenTheRoadCrossingTheBorderIsRemoved_ThenTheRoadNodeAcrossTheBorderIsNotSent()
    {
        var zipArchive = BuildArchive(change => change.DataSet.RemoveRoadSegment(CrossingSegmentId));

        var changes = await TranslateSucceeds(zipArchive);

        NothingIsSentForTheRoadNodeAcrossTheBorder(changes);
    }

    // Leaving the road node out is a decision, and the changes say so: whoever checks what became of the road nodes
    // of the extract can tell it from a road node that got lost on the way.
    [Fact]
    public async Task WhenTheRoadCrossingTheBorderIsRemoved_ThenTheRoadNodeAcrossTheBorderIsNamedAsLeftForAnotherInwinning()
    {
        var zipArchive = BuildArchive(change => change.DataSet.RemoveRoadSegment(CrossingSegmentId));

        var changes = await TranslateSucceeds(zipArchive);

        changes.GetRoadNodeIdsLeftForAnotherInwinning().Should().BeEquivalentTo([new RoadNodeId(AcrossNodeId)]);
    }

    // The road node across the border is a schijnknoop: only one road of gemeente B runs on from where the road of
    // gemeente A ended. A schijnknoop of the extract is normally either merged away or collected, and an upload that
    // does neither with one is refused - so this is the case where being named as left out matters.
    [Fact]
    public async Task WhenTheRoadCrossingTheBorderIsRemovedAndTheRoadNodeAcrossTheBorderIsASchijnknoop_ThenItIsNotSentAndNamedAsLeftForAnotherInwinning()
    {
        var zipArchive = BuildArchive(
            change => change.DataSet.RemoveRoadSegment(CrossingSegmentId),
            roadNodeAcrossTheBorderIsSchijnknoop: true);

        var changes = await TranslateSucceeds(zipArchive);

        NothingIsSentForTheRoadNodeAcrossTheBorder(changes);
        changes.GetRoadNodeIdsLeftForAnotherInwinning().Should().BeEquivalentTo([new RoadNodeId(AcrossNodeId)]);
    }

    // The same when no road of gemeente B meets at the road node. It is an eindknoop without a road then, which the
    // uploader should have removed - but that is the road network's to say, it knows what else runs to the road node.
    [Fact]
    public async Task WhenTheRoadCrossingTheBorderIsRemovedAndNoRoadIsLeftAtTheRoadNode_ThenTheRoadNodeAcrossTheBorderIsNotSentEither()
    {
        var zipArchive = BuildArchive(
            change => change.DataSet.RemoveRoadSegment(CrossingSegmentId),
            neighbourHasRoadsAtTheRoadNode: false);

        var changes = await TranslateSucceeds(zipArchive);

        NothingIsSentForTheRoadNodeAcrossTheBorder(changes);
    }

    // The road nodes on this side are still the upload's own. The one the removed road ran from keeps its other road.
    [Fact]
    public async Task WhenTheRoadCrossingTheBorderIsRemoved_ThenTheRoadNodesInsideTheContourAreStillCollected()
    {
        var zipArchive = BuildArchive(change => change.DataSet.RemoveRoadSegment(CrossingSegmentId));

        var changes = await TranslateSucceeds(zipArchive);

        changes.OfType<ModifyRoadNodeChange>().Select(x => x.RoadNodeId).Should()
            .Contain([new RoadNodeId(WestNodeId), new RoadNodeId(InsideNodeId)]);
    }

    // Both conditions have to hold. As long as the road still runs to it, the road node across the border is
    // collected along with that road: lying outside the contour is not enough to leave it out.
    [Fact]
    public async Task WhenTheRoadCrossingTheBorderIsKept_ThenTheRoadNodeAcrossTheBorderIsCollected()
    {
        var zipArchive = BuildArchive(_ => { });

        var changes = await TranslateSucceeds(zipArchive);

        changes.OfType<ModifyRoadNodeChange>().Should().ContainSingle(x => x.RoadNodeId == new RoadNodeId(AcrossNodeId));
        changes.GetRoadNodeIdsLeftForAnotherInwinning().Should().BeEmpty();
    }

    // And the other way around: a road node inside the contour that is left without a road is the uploader's own to
    // clean up, so it is still sent and it is the road network's to refuse it (RoadNodeNotConnectedToAnySegment).
    [Fact]
    public async Task WhenARoadInsideTheContourIsRemoved_ThenTheRoadNodeLeftWithoutARoadInsideTheContourIsStillSent()
    {
        var zipArchive = BuildArchive(change => change.DataSet.RemoveRoadSegment(InsideSegmentId));

        var changes = await TranslateSucceeds(zipArchive);

        changes.OfType<ModifyRoadNodeChange>().Should().ContainSingle(x => x.RoadNodeId == new RoadNodeId(WestNodeId));
        changes.GetRoadNodeIdsLeftForAnotherInwinning().Should().BeEmpty();
    }

    // The uploader removes the road node as well. No road of gemeente B meets at it, so removing the road left it an
    // eindknoop without a road. That removal is sent, whichever side of the border the road node lies on.
    [Fact]
    public async Task WhenTheRoadCrossingTheBorderAndItsRoadNodeAcrossTheBorderAreRemoved_ThenTheRoadNodeIsRemoved()
    {
        var zipArchive = BuildArchive(
            change =>
            {
                change.DataSet.RemoveRoadSegment(CrossingSegmentId);
                RemoveRoadNode(change.DataSet, AcrossNodeId);
            },
            neighbourHasRoadsAtTheRoadNode: false);

        var changes = await TranslateSucceeds(zipArchive);

        changes.OfType<RemoveRoadNodeChange>().Should().ContainSingle(x => x.RoadNodeId == new RoadNodeId(AcrossNodeId));
        changes.GetRoadNodeIdsLeftForAnotherInwinning().Should().BeEmpty();
    }

    // The roads of gemeente B still meet at the road node and the uploader removes it anyway. The removal is sent all
    // the same, and the road network refuses it: those roads would be left without the road node they run to.
    [Fact]
    public async Task WhenTheRoadCrossingTheBorderAndItsRoadNodeAcrossTheBorderAreRemovedWhileRoadsOfTheNeighbourMeetThere_ThenTheRoadNodeIsRemoved()
    {
        var zipArchive = BuildArchive(
            change =>
            {
                change.DataSet.RemoveRoadSegment(CrossingSegmentId);
                RemoveRoadNode(change.DataSet, AcrossNodeId);
            });

        var changes = await TranslateSucceeds(zipArchive);

        changes.OfType<RemoveRoadNodeChange>().Should().ContainSingle(x => x.RoadNodeId == new RoadNodeId(AcrossNodeId));
        changes.GetRoadNodeIdsLeftForAnotherInwinning().Should().BeEmpty();
    }

    private static void NothingIsSentForTheRoadNodeAcrossTheBorder(TranslatedChanges changes)
    {
        changes.OfType<ModifyRoadNodeChange>().Should().NotContain(x => x.RoadNodeId == new RoadNodeId(AcrossNodeId));
        changes.OfType<AddRoadNodeChange>().Should().NotContain(x => x.TemporaryId == new RoadNodeId(AcrossNodeId));
        changes.OfType<RemoveRoadNodeChange>().Should().NotContain(x => x.RoadNodeId == new RoadNodeId(AcrossNodeId));
    }

    private System.IO.Compression.ZipArchive BuildArchive(
        Action<ExtractsZipArchiveChangeDataSetBuilder> change,
        bool neighbourHasRoadsAtTheRoadNode = true,
        bool roadNodeAcrossTheBorderIsSchijnknoop = false)
    {
        return new InwinningZipArchiveBuilder(fixture => fixture.Freeze(RoadSegmentStatusV2.Gerealiseerd))
            .WithIntegration((builder, _) =>
            {
                builder.DataSet.Clear();

                if (!neighbourHasRoadsAtTheRoadNode)
                {
                    return;
                }

                // The road node across the border itself is in the extract, so the integration data only holds the
                // far ends of the roads of gemeente B (see RoadNodesZipArchiveWriter.WriteIntegration).
                AddRoadNode(builder, builder.DataSet, EastNodeId, East, RoadNodeTypeV2.Eindknoop);
                AddRoadSegment(builder, builder.DataSet, EastSegmentId, Across, East);

                // A schijnknoop has exactly two roads: the one crossing the border and a single one of gemeente B.
                if (roadNodeAcrossTheBorderIsSchijnknoop)
                {
                    return;
                }

                AddRoadNode(builder, builder.DataSet, SouthNodeId, South, RoadNodeTypeV2.Eindknoop);
                AddRoadSegment(builder, builder.DataSet, SouthSegmentId, Across, South);
            })
            .WithExtract((builder, _) =>
            {
                builder.DataSet.Clear();

                AddRoadNode(builder, builder.DataSet, WestNodeId, West, RoadNodeTypeV2.Eindknoop);
                AddRoadNode(builder, builder.DataSet, InsideNodeId, Inside, RoadNodeTypeV2.Validatieknoop);
                AddRoadNode(builder, builder.DataSet, AcrossNodeId, Across, roadNodeAcrossTheBorderIsSchijnknoop
                    ? RoadNodeTypeV2.Schijnknoop
                    : neighbourHasRoadsAtTheRoadNode ? RoadNodeTypeV2.EchteKnoop : RoadNodeTypeV2.Eindknoop);

                AddRoadSegment(builder, builder.DataSet, InsideSegmentId, West, Inside);
                AddRoadSegment(builder, builder.DataSet, CrossingSegmentId, Inside, Across);

                builder.DataSet.TransactionZoneShapeRecords[0].Geometry = ContourOfGemeenteA();
            })
            .WithChange((builder, context) =>
            {
                builder.DataSet.Clear();

                // The upload starts out as the extract it was taken from.
                var extract = context.Extract.DataSet;
                var manager = new RecyclableMemoryStreamManager();

                builder.DataSet.RoadNodeDbaseRecords.AddRange(extract.RoadNodeDbaseRecords.Select(x => x.Clone(manager, FileEncoding.UTF8)));
                builder.DataSet.RoadNodeShapeRecords.AddRange(extract.RoadNodeShapeRecords.Select(x => x.Clone()));
                builder.DataSet.RoadSegmentDbaseRecords.AddRange(extract.RoadSegmentDbaseRecords.Select(x => x.Clone(manager, FileEncoding.UTF8)));
                builder.DataSet.RoadSegmentShapeRecords.AddRange(extract.RoadSegmentShapeRecords.Select(x => x.Clone()));

                builder.DataSet.TransactionZoneShapeRecords[0].Geometry = ContourOfGemeenteA();

                change(builder);
            })
            .Build();
    }

    private static void AddRoadNode(RecordBuilder builder, ZipArchiveIntegrationDataSet dataSet, int id, Point location, RoadNodeTypeV2 type)
    {
        dataSet.RoadNodeShapeRecords.Add(builder.CreateRoadNodeShapeRecord(location));
        dataSet.RoadNodeDbaseRecords.Add(builder.CreateRoadNodeDbaseRecord(x =>
        {
            x.WK_OIDN.Value = id;
            x.TYPE.Value = type;
            x.GRENSKNOOP.Value = 0;
        }));
    }

    private static void AddRoadSegment(RecordBuilder builder, ZipArchiveIntegrationDataSet dataSet, int id, Point from, Point to)
    {
        dataSet.RoadSegmentShapeRecords.Add(builder.CreateRoadSegmentShapeRecord(new LineString([from.Coordinate, to.Coordinate])));
        dataSet.RoadSegmentDbaseRecords.Add(builder.CreateRoadSegmentDbaseRecord(x =>
        {
            x.WS_TEMPID.Value = id;
            x.WS_OIDN.Value = id;
        }));
    }

    private static void RemoveRoadNode(ZipArchiveIntegrationDataSet dataSet, int id)
    {
        var index = dataSet.RoadNodeDbaseRecords.FindIndex(x => x.WK_OIDN.Value == id);
        dataSet.RoadNodeDbaseRecords.RemoveAt(index);
        dataSet.RoadNodeShapeRecords.RemoveAt(index);
    }

    // Everything west of the border, so the road node across it lies 20 metres outside.
    private static MultiPolygon ContourOfGemeenteA()
    {
        return new Polygon(new LinearRing([
                new Coordinate(BorderX - 200, 649900),
                new Coordinate(BorderX, 649900),
                new Coordinate(BorderX, 650100),
                new Coordinate(BorderX - 200, 650100),
                new Coordinate(BorderX - 200, 649900)
            ]))
            .WithSrid(WellknownSrids.Lambert08)
            .ToMultiPolygon();
    }

    private static Point At(double x, double y)
    {
        return new Point(x, y).WithSrid(WellknownSrids.Lambert08);
    }
}
