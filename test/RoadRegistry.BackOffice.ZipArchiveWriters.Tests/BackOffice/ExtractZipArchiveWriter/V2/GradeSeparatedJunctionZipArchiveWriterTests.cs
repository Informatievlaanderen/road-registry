namespace RoadRegistry.BackOffice.ZipArchiveWriters.Tests.BackOffice.ExtractZipArchiveWriter.V2;

using System.IO.Compression;
using System.Text;
using Be.Vlaanderen.Basisregisters.Shaperon;
using FluentAssertions;
using Microsoft.IO;
using Moq;
using NetTopologySuite.Geometries;
using RoadRegistry.BackOffice.ZipArchiveWriters.ExtractHost.V2;
using RoadRegistry.Editor.Schema.Extensions;
using RoadRegistry.Editor.Schema.GradeSeparatedJunctions;
using RoadRegistry.Extracts;
using RoadRegistry.Extracts.Schemas.ExtractV1.GradeSeparatedJuntions;
using IZipArchiveDataProvider = ExtractHost.IZipArchiveDataProvider;

// Road segments 6 and 7 are editable, road segments 4 and 5 are in the integratiedata.
public class GradeSeparatedJunctionZipArchiveWriterTests
{
    private static readonly GeometryFactory Factory = NetTopologySuite.NtsGeometryServices.Instance.CreateGeometryFactory(WellknownSrids.Lambert72);
    private static readonly RecyclableMemoryStreamManager MemoryStreamManager = new();

    private const int BothEditable = 1, UpperIsIntegration = 2, LowerIsIntegration = 3, BothIntegration = 4;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhenAtLeastOneRoadSegmentIsNotIntegration_ThenJunctionIsInExtractAndChange(bool useEditableExtractDataNearInwinning)
    {
        using var archive = await Write(isInformative: false, useEditableExtractDataNearInwinning);

        ReadJunctionIds(archive, "eRltOgkruising.dbf").Should().BeEquivalentTo([BothEditable, UpperIsIntegration, LowerIsIntegration]);
        ReadJunctionIds(archive, "RltOgkruising.dbf").Should().BeEquivalentTo([BothEditable, UpperIsIntegration, LowerIsIntegration]);
    }

    [Fact]
    public async Task WhenInformative_ThenJunctionWithOneIntegrationRoadSegmentIsInExtract()
    {
        using var archive = await Write(isInformative: true, useEditableExtractDataNearInwinning: true);

        ReadJunctionIds(archive, "eRltOgkruising.dbf").Should().BeEquivalentTo([BothEditable, UpperIsIntegration, LowerIsIntegration]);
        archive.GetEntry("RltOgkruising.dbf").Should().BeNull();
    }

    private static async Task<ZipArchive> Write(bool isInformative, bool useEditableExtractDataNearInwinning)
    {
        var contour = (IPolygonal)Factory.ToGeometry(new Envelope(0, 100, 0, 100));

        var zipArchiveDataProvider = new Mock<IZipArchiveDataProvider>();
        zipArchiveDataProvider
            .SetupGet(x => x.UseEditableExtractDataNearInwinning)
            .Returns(useEditableExtractDataNearInwinning);
        zipArchiveDataProvider
            .Setup(x => x.GetEditableRoadSegmentIds(It.IsAny<IPolygonal>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<int> { 6, 7 });
        zipArchiveDataProvider
            .Setup(x => x.GetGradeSeparatedJunctions(It.IsAny<IPolygonal>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([
                BuildJunction(BothEditable, upperRoadSegmentId: 6, lowerRoadSegmentId: 7),
                BuildJunction(UpperIsIntegration, upperRoadSegmentId: 5, lowerRoadSegmentId: 7),
                BuildJunction(LowerIsIntegration, upperRoadSegmentId: 6, lowerRoadSegmentId: 4),
                BuildJunction(BothIntegration, upperRoadSegmentId: 4, lowerRoadSegmentId: 5)
            ]);

        var request = new RoadNetworkExtractAssemblyRequest(
            DownloadId.Parse("099fcc817c4143609a274a00d2d5cabe"),
            new ExtractDescription("ogk"),
            contour,
            isInformative: isInformative,
            zipArchiveWriterVersion: null);

        var archive = new ZipArchive(new MemoryStream(), ZipArchiveMode.Update, false, Encoding.UTF8);
        await new GradeSeparatedJunctionZipArchiveWriter(MemoryStreamManager, Encoding.UTF8)
            .WriteAsync(archive, request, zipArchiveDataProvider.Object, CancellationToken.None);

        return archive;
    }

    private static GradeSeparatedJunctionRecord BuildJunction(int id, int upperRoadSegmentId, int lowerRoadSegmentId)
    {
        return new GradeSeparatedJunctionRecord
        {
            Id = id,
            UpperRoadSegmentId = upperRoadSegmentId,
            LowerRoadSegmentId = lowerRoadSegmentId,
            DbaseRecord = new GradeSeparatedJunctionDbaseRecord
            {
                OK_OIDN = { Value = id },
                TYPE = { Value = GradeSeparatedJunctionType.Bridge.Translation.Identifier },
                LBLTYPE = { Value = GradeSeparatedJunctionType.Bridge.Translation.Name },
                BO_WS_OIDN = { Value = upperRoadSegmentId },
                ON_WS_OIDN = { Value = lowerRoadSegmentId },
                BEGINTIJD = { Value = new DateTime(2026, 1, 1) },
                BEGINORG = { Value = "TEST" },
                LBLBGNORG = { Value = "TEST" }
            }.ToBytes(MemoryStreamManager, Encoding.UTF8)
        };
    }

    private static IReadOnlyList<int> ReadJunctionIds(ZipArchive archive, string entryName)
    {
        using var stream = archive.GetEntry(entryName)!.Open();
        using var reader = new BinaryReader(stream, Encoding.UTF8);

        var header = DbaseFileHeader.Read(reader, new DbaseFileHeaderReadBehavior(true));
        using var records = header.CreateDbaseRecordEnumerator<GradeSeparatedJunctionDbaseRecord>(reader);
        var ids = new List<int>();
        while (records.MoveNext())
        {
            ids.Add(records.Current!.OK_OIDN.Value);
        }

        return ids;
    }
}
