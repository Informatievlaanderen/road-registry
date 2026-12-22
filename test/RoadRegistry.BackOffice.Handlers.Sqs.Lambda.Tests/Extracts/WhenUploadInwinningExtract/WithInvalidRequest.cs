namespace RoadRegistry.BackOffice.Handlers.Sqs.Lambda.Tests.Extracts.WhenUploadInwinningExtract;

using AutoFixture;
using Be.Vlaanderen.Basisregisters.BlobStore;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using RoadRegistry.BackOffice.Handlers.Sqs.Extracts;
using RoadRegistry.BackOffice.Handlers.Sqs.Lambda.Actions.UploadExtract;
using RoadRegistry.BackOffice.Handlers.Sqs.Lambda.Actions.UploadInwinningExtract;
using RoadRegistry.BackOffice.Uploads;
using RoadRegistry.Extensions;
using RoadRegistry.Extracts.Schema;
using RoadRegistry.Tests.BackOffice.Extracts.Inwinning;
using TicketingService.Abstractions;
using Xunit.Abstractions;
using Polygon = NetTopologySuite.Geometries.Polygon;

public class WithInvalidRequest : WhenUploadInwinningExtractTestBase
{
    public WithInvalidRequest(ITestOutputHelper outputHelper) : base(outputHelper)
    {
    }

    [Fact]
    public async Task WhenTransactionZoneHasChanged_ThenError()
    {
        // Arrange
        var downloadId = Fixture.Create<DownloadId>();
        var extractRequestId = Fixture.Create<ExtractRequestId>();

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
        ExtractsDbContext.ExtractDownloads.Add(new()
        {
            DownloadId = downloadId,
            ExtractRequestId = extractRequestId,
            Contour = Polygon.Empty,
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
                        .WithChange((builder, _) =>
                        {
                            builder.TestData.TransactionZoneShapeRecord.Geometry = builder.TestData.TransactionZoneShapeRecord.Geometry.Buffer(-0.1).ToMultiPolygon();
                        })
                        .BuildArchiveStream();
                    return Task.FromResult<Stream>(archiveStream);
                }));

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
                new FakeInwinningZipArchiveFeatureCompareTranslator(),
                new FakeExtractUploadFailedEmailClient(),
                TicketingMock.Object
            ));

        // Assert
        TicketingMock.VerifyThatTicketHasError(code: "ErrorTransactionZoneHasChanged");
    }

    [Fact]
    public async Task WhenActualSchijnknoopIsNotRemovedOrModified_ThenErrorIsLoggedAndUploadFailsValidation()
    {
        // Arrange
        var downloadId = Fixture.Create<DownloadId>();
        var extractRequestId = Fixture.Create<ExtractRequestId>();
        var uploadId = ObjectProvider.Create<UploadId>();
        var schijnknoopId = new RoadNodeId(1534370);
        var loggerFactory = new CapturingLoggerFactory();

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

        // Act
        await HandleRequest(new UploadInwinningExtractSqsRequest
            {
                DownloadId = downloadId,
                UploadId = uploadId,
                ExtractRequestId = extractRequestId
            },
            extractUploader: new InwinningExtractUploader(
                ExtractsDbContext,
                new RoadNetworkUploadsBlobClient(blobClientMock.Object),
                new FakeInwinningZipArchiveFeatureCompareTranslator(),
                new FakeExtractUploadFailedEmailClient(),
                TicketingMock.Object
            ),
            loggerFactory: loggerFactory);

        // Assert
        // It is our bug rather than the caller's, so it reaches us as an error ...
        loggerFactory.Entries.Should().Contain(x => x.Level == LogLevel.Error
                                                    && x.Message.StartsWith("BUG: upload inwinning extract")
                                                    && x.Message.Contains($"schijnknopen {schijnknoopId} are not removed/modified from the extract"));

        // ... while the caller gets a validation failure that names the road node and frees the extract for a next upload.
        var ticketError = TicketingMock.Invocations
            .Where(x => x.Method.Name == nameof(ITicketing.Error))
            .Select(x => (TicketError)x.Arguments[1])
            .Should().ContainSingle().Subject;
        ticketError.ErrorCode.Should().Be("ErrorInwinningSchijnknopenNietVerwerkt");
        ticketError.ErrorMessage.Should().Contain(schijnknoopId.ToString()).And.Contain("gemeld aan de beheerders van het Wegenregister");

        var extractUpload = ExtractsDbContext.ExtractUploads.Single(x => x.UploadId == uploadId.ToGuid());
        extractUpload.Status.Should().Be(ExtractUploadStatus.AutomaticValidationFailed);
    }

    [Fact]
    public async Task GivenCompletedInwinningszone_ThenException()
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
            Completed = true
        });

        await ExtractsDbContext.SaveChangesAsync();

        // Act
        await HandleRequest(request);

        // Assert
        TicketingMock.Verify(x =>
            x.Error(
                request.TicketId,
                It.Is<TicketError>(e => e.ErrorCode == "InwinningszoneIsGesloten"),
                CancellationToken.None
            )
        );
    }

    private sealed class CapturingLoggerFactory : ILoggerFactory
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];

        public ILogger CreateLogger(string categoryName) => new CapturingLogger(Entries);

        public void AddProvider(ILoggerProvider provider)
        {
        }

        public void Dispose()
        {
        }

        private sealed class CapturingLogger : ILogger
        {
            private readonly List<(LogLevel Level, string Message)> _entries;

            public CapturingLogger(List<(LogLevel Level, string Message)> entries)
            {
                _entries = entries;
            }

            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                _entries.Add((logLevel, formatter(state, exception)));
            }
        }
    }
}
