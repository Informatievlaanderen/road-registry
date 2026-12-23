namespace RoadRegistry.BackOffice.Handlers.Sqs.Lambda.Tests.Extracts.WhenUploadInwinningExtract;

using AutoFixture;
using Be.Vlaanderen.Basisregisters.BlobStore;
using FluentAssertions;
using Moq;
using RoadNetwork;
using RoadRegistry.BackOffice.Handlers.Sqs.Lambda.Actions.UploadExtract;
using RoadRegistry.BackOffice.Handlers.Sqs.Lambda.Actions.UploadInwinningExtract;
using RoadRegistry.BackOffice.Uploads;
using RoadRegistry.Extensions;
using RoadRegistry.RoadNode.Changes;
using RoadRegistry.Tests.BackOffice.Extracts.Inwinning;
using Sqs.Extracts;
using TicketingService.Abstractions;
using Xunit.Abstractions;
using Polygon = NetTopologySuite.Geometries.Polygon;
using TranslatedChanges = RoadRegistry.Extracts.FeatureCompare.Inwinning.TranslatedChanges;

public class WithValidRequest : WhenUploadInwinningExtractTestBase
{
    public WithValidRequest(ITestOutputHelper outputHelper) : base(outputHelper)
    {
    }

    [Fact]
    public async Task ThenSucceeded()
    {
        // Arrange
        var downloadId = ObjectProvider.Create<DownloadId>();
        var request = new UploadInwinningExtractSqsRequest
        {
            DownloadId = downloadId,
            UploadId = ObjectProvider.Create<UploadId>(),
            ExtractRequestId = ObjectProvider.Create<ExtractRequestId>()
        };

        ExtractsDbContext.Inwinningszones.Add(new()
        {
            NisCode = ObjectProvider.Create<string>(),
            Contour = Polygon.Empty,
            Operator = ObjectProvider.Create<string>(),
            DownloadId = downloadId,
            Completed = false
        });

        await ExtractsDbContext.SaveChangesAsync();

        // Act
        var sqsRequest = await HandleRequest(request);

        // Assert
        TicketingMock.Verify(x =>
            x.Pending(
                sqsRequest.TicketId,
                CancellationToken.None
            ), Times.Never
        );
        TicketingMock.Verify(x =>
            x.Complete(
                sqsRequest.TicketId,
                It.IsAny<TicketResult>(),
                CancellationToken.None
            ), Times.Never
        );

        MediatorMock
            .Verify(x => x.Send(
                It.Is<MigrateDryRunRoadNetworkSqsRequest>(r => r.MigrateRoadNetworkSqsRequest.DownloadId == downloadId),
                It.IsAny<CancellationToken>()), Times.Once);
    }

    // A schijnknoop of the extract that lies across the border of the zone and that no road of the upload runs to any
    // more is neither removed nor modified: the feature compare leaves it for the inwinning of the neighbouring
    // municipality and says so. That is a decision, not a schijnknoop that got lost, so the upload goes through.
    [Fact]
    public async Task WhenActualSchijnknoopIsLeftForAnotherInwinning_ThenSucceeded()
    {
        // Arrange
        var downloadId = Fixture.Create<DownloadId>();
        var extractRequestId = Fixture.Create<ExtractRequestId>();
        var schijnknoopId = new RoadNodeId(1534370);

        ExtractsDbContext.Inwinningszones.Add(new()
        {
            NisCode = ObjectProvider.Create<string>(),
            Contour = Polygon.Empty,
            Operator = ObjectProvider.Create<string>(),
            DownloadId = downloadId,
            Completed = false
        });

        ExtractsDbContext.ExtractRequests.Add(new()
        {
            ExtractRequestId = extractRequestId,
            CurrentDownloadId = downloadId,
            Description = Fixture.Create<string>()
        });
        var transactionZoneGeometry = Fixture.Create<Polygon>().ToMultiPolygon();
        ExtractsDbContext.ExtractDownloads.Add(new()
        {
            DownloadId = downloadId,
            ExtractRequestId = extractRequestId,
            Contour = transactionZoneGeometry,
            DownloadedOn = DateTimeOffset.Now
        });
        await ExtractsDbContext.SaveChangesAsync();

        var blobClientMock = new Mock<IBlobClient>();
        blobClientMock
            .Setup(x => x.GetBlobAsync(It.IsAny<BlobName>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BlobObject(new BlobName("archive.zip"),
                Metadata.None.Add(new KeyValuePair<MetadataKey, string>(new MetadataKey("guardduty-malware-scan-status"), "NO_THREATS_FOUND")),
                ContentType.Parse("application/zip"),
                _ =>
                {
                    var archiveStream = new InwinningZipArchiveBuilder()
                        .WithExtract((builder, _) =>
                        {
                            builder.DataSet.RoadNodeDbaseRecords.Add(builder.CreateRoadNodeDbaseRecord(x =>
                            {
                                x.WK_OIDN.Value = schijnknoopId;
                                x.TYPE.Value = RoadNodeTypeV2.Schijnknoop;
                            }));
                            builder.DataSet.RoadNodeShapeRecords.Add(builder.CreateRoadNodeShapeRecord());
                        })
                        .WithChange((builder, _) =>
                        {
                            builder.TestData.TransactionZoneShapeRecord.Geometry = transactionZoneGeometry;
                        })
                        .BuildArchiveStream();
                    return Task.FromResult<Stream>(archiveStream);
                }));

        // The feature compare collected the schijnknoop at first and then left it out again.
        var translatedChanges = TranslatedChanges.Empty.AppendChange(new ModifyRoadNodeChange { RoadNodeId = schijnknoopId });
        translatedChanges.TryLeaveRoadNodeForAnotherInwinning(schijnknoopId).Should().BeTrue();

        // Act
        await HandleRequest(new UploadInwinningExtractSqsRequest
            {
                DownloadId = downloadId,
                UploadId = ObjectProvider.Create<UploadId>(),
                ExtractRequestId = extractRequestId
            },
            extractUploader: new InwinningExtractUploader(
                ExtractsDbContext,
                new RoadNetworkUploadsBlobClient(blobClientMock.Object),
                new FakeInwinningZipArchiveFeatureCompareTranslator(translatedChanges),
                new FakeExtractUploadFailedEmailClient(),
                TicketingMock.Object
            ));

        // Assert
        TicketingMock.Verify(x => x.Error(It.IsAny<Guid>(), It.IsAny<TicketError>(), It.IsAny<CancellationToken>()), Times.Never);

        // Nothing is sent for the schijnknoop itself.
        MediatorMock
            .Verify(x => x.Send(
                It.Is<MigrateDryRunRoadNetworkSqsRequest>(r => r.MigrateRoadNetworkSqsRequest.DownloadId == downloadId
                                                              && r.MigrateRoadNetworkSqsRequest.Changes.Count == 0),
                It.IsAny<CancellationToken>()), Times.Once);
    }
}
