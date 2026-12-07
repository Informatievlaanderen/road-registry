namespace RoadRegistry.Jobs.Processor.Tests
{
    using System.Text;
    using AutoFixture;
    using BackOffice;
    using BackOffice.Abstractions.Jobs;
    using BackOffice.Uploads;
    using Be.Vlaanderen.Basisregisters.BlobStore;
    using Extracts;
    using Extracts.Schema;
    using FluentAssertions;
    using Infrastructure.Options;
    using MediatR;
    using Microsoft.Extensions.Hosting;
    using Microsoft.Extensions.Logging.Abstractions;
    using Moq;
    using NetTopologySuite.Geometries;
    using RoadRegistry.Tests.BackOffice.Scenarios;
    using TicketingService.Abstractions;

    public partial class JobsProcessorTests
    {
        // What is stashed can be downloaded again by another user, so a delivery that is not an archive must not get
        // that far.
        [Theory]
        [InlineData(UploadType.ExtractsV2)]
        [InlineData(UploadType.DomainV2)]
        [InlineData(UploadType.Inwinning)]
        public async Task WhenTheDeliveryIsNotAZipArchive_ThenItIsRefusedAndNotStashed(UploadType uploadType)
        {
            var fixture = new RoadNetworkTestData().ObjectProvider;
            var mockTicketing = new Mock<ITicketing>();
            var blobClient = new Mock<IBlobClient>();
            var mockMediator = new Mock<IMediator>();
            var jobsContext = new FakeJobsContextFactory().CreateDbContext();

            var ticketId = Guid.NewGuid();
            var downloadId = Guid.NewGuid();

            var job = new Job(DateTimeOffset.Now, JobStatus.Created, uploadType, ticketId)
            {
                DownloadId = downloadId,
                OperatorName = fixture.Create<string>().Substring(0, 20)
            };
            jobsContext.Jobs.Add(job);
            await jobsContext.SaveChangesAsync(CancellationToken.None);

            var blobName = new BlobName(job.ReceivedBlobName);

            blobClient
                .Setup(x => x.BlobExistsAsync(blobName, It.IsAny<CancellationToken>()))
                .ReturnsAsync(true);
            blobClient
                .Setup(x => x.GetBlobAsync(blobName, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new BlobObject(
                    blobName,
                    Metadata.None
                        .Add(new KeyValuePair<MetadataKey, string>(new MetadataKey("guardduty-malware-scan-status"), "NO_THREATS_FOUND")),
                    ContentType.Parse("binary/octet-stream"),
                    _ => Task.FromResult<Stream>(new MemoryStream(Encoding.UTF8.GetBytes("<html><script>alert(1)</script></html>")))));

            var extractsDbContext = new FakeExtractsDbContextFactory().CreateDbContext();
            var extractRequestId = fixture.Create<ExtractRequestId>();
            extractsDbContext.ExtractRequests.Add(new ExtractRequest
            {
                ExtractRequestId = extractRequestId,
                Description = fixture.Create<string>()
            });
            extractsDbContext.ExtractDownloads.Add(new ExtractDownload
            {
                DownloadId = downloadId,
                Contour = Polygon.Empty,
                ExtractRequestId = extractRequestId
            });
            await extractsDbContext.SaveChangesAsync();

            var sut = new JobsProcessor(
                new JobsProcessorOptions
                {
                    MaxJobLifeTimeInMinutes = 65
                },
                jobsContext,
                mockTicketing.Object,
                new RoadNetworkJobsBlobClient(blobClient.Object),
                mockMediator.Object,
                Mock.Of<IExtractRequestCleaner>(),
                new RoadNetworkUploadsBlobClient(blobClient.Object),
                extractsDbContext,
                new NullLoggerFactory(),
                Mock.Of<IHostApplicationLifetime>());

            // Act
            await sut.RunOnceAsync(CancellationToken.None);

            // Assert
            jobsContext.Jobs.First().Status.Should().Be(JobStatus.Error);

            mockTicketing.Verify(x => x.Error(
                ticketId,
                It.Is<TicketError>(ticketError => ticketError.Errors.First().ErrorCode == "ArchiefCorrupt"),
                It.IsAny<CancellationToken>()), Times.Once);

            blobClient.Invocations.Should().NotContain(x => x.Method.Name == nameof(IBlobClient.CreateBlobAsync));
            mockMediator.Invocations.Should().BeEmpty();
            extractsDbContext.ExtractUploads.Should().BeEmpty();
        }
    }
}
