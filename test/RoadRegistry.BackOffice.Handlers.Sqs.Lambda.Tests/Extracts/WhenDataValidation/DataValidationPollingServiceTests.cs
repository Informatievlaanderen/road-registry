namespace RoadRegistry.BackOffice.Handlers.Sqs.Lambda.Tests.Extracts.WhenDataValidation;

using AutoFixture;
using BackOffice.Uploads;
using FluentAssertions;
using MediatR;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NetTopologySuite.Geometries;
using RoadNetwork;
using RoadRegistry.BackOffice.FeatureToggles;
using RoadRegistry.Extracts.DataValidation;
using RoadRegistry.Extracts.Schema;
using RoadRegistry.Tests;
using TicketingService.Abstractions;
using Xunit.Abstractions;

public class DataValidationPollingServiceTests : WhenDataValidationTestBase
{
    private const string QualityReportUrl = "https://example.org/kwaliteitsrapport.html";

    private readonly SqsJsonMessageSerializer _serializer = new(new FakeSqsOptions(), SqsJsonMessageAssemblies.Assemblies);
    private readonly Mock<IMediator> _mediatorMock = new();

    public DataValidationPollingServiceTests(ITestOutputHelper outputHelper) : base(outputHelper)
    {
    }

    [Fact]
    public async Task WhenApproved_ThenQualityReportIsStoredAndUploadIsAccepted()
    {
        // Arrange
        var migrateRoadNetworkSqsRequest = await AddDelivery();
        PollDeliveryReturns(ValidationResult.Approved);

        // Act
        await RunAsync();

        // Assert: on an approval the quality report is kept (so the UI always shows at least one), the migrate request is
        // sent and the queue item is completed.
        var upload = ExtractsDbContext.ExtractUploads.Single(x => x.UploadId == migrateRoadNetworkSqsRequest.UploadId.ToGuid());
        upload.QualityReportUrl.Should().Be(QualityReportUrl);

        var queueItem = ExtractsDbContext.DataValidationQueue.Single(x => x.UploadId == migrateRoadNetworkSqsRequest.UploadId.ToGuid());
        queueItem.Completed.Should().BeTrue();

        _mediatorMock.Verify(x => x.Send(It.IsAny<MigrateRoadNetworkSqsRequest>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task WhenRejected_ThenTheUploadFailsButPollingContinues()
    {
        // Arrange
        var migrateRoadNetworkSqsRequest = await AddDelivery();
        PollDeliveryReturns(ValidationResult.Rejected);

        // Act
        await RunAsync();

        // Assert: the uploader is told the delivery was rejected, but Datavalidatie can still reopen it, so the queue item
        // stays open to be polled again.
        var upload = ExtractsDbContext.ExtractUploads.Single(x => x.UploadId == migrateRoadNetworkSqsRequest.UploadId.ToGuid());
        upload.Status.Should().Be(ExtractUploadStatus.ManualValidationFailed);
        upload.QualityReportUrl.Should().Be(QualityReportUrl);

        var queueItem = ExtractsDbContext.DataValidationQueue.Single(x => x.UploadId == migrateRoadNetworkSqsRequest.UploadId.ToGuid());
        queueItem.Completed.Should().BeFalse();
        queueItem.RejectedOn.Should().NotBeNull();

        TicketingMock.Verify(x => x.Error(migrateRoadNetworkSqsRequest.TicketId, It.IsAny<TicketError>(), It.IsAny<CancellationToken>()), Times.Once);
        _mediatorMock.Verify(x => x.Send(It.IsAny<MigrateRoadNetworkSqsRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task WhenStillRejected_ThenTheRejectionIsNotReportedAgain()
    {
        // Arrange
        var migrateRoadNetworkSqsRequest = await AddDelivery();
        PollDeliveryReturns(ValidationResult.Rejected);

        // Act: the hourly job runs again while the delivery is still rejected.
        await RunAsync();
        await RunAsync();

        // Assert: the uploader is not told the same thing twice, and we keep polling.
        TicketingMock.Verify(x => x.Error(migrateRoadNetworkSqsRequest.TicketId, It.IsAny<TicketError>(), It.IsAny<CancellationToken>()), Times.Once);

        var queueItem = ExtractsDbContext.DataValidationQueue.Single(x => x.UploadId == migrateRoadNetworkSqsRequest.UploadId.ToGuid());
        queueItem.Completed.Should().BeFalse();
    }

    [Fact]
    public async Task WhenApprovedAfterARejection_ThenTheUploadIsAcceptedAfterAll()
    {
        // Arrange: a delivery that was rejected an hour ago and has been reopened and approved by Datavalidatie since.
        var migrateRoadNetworkSqsRequest = await AddDelivery(
            uploadStatus: ExtractUploadStatus.ManualValidationFailed,
            rejectedOn: DateTimeOffset.UtcNow.AddHours(-1));
        PollDeliveryReturns(ValidationResult.Approved);

        // Act
        await RunAsync();

        // Assert: the upload and its ticket are put back where an approval expects to find them, the migrate request is
        // sent and the queue item is completed.
        var upload = ExtractsDbContext.ExtractUploads.Single(x => x.UploadId == migrateRoadNetworkSqsRequest.UploadId.ToGuid());
        upload.Status.Should().Be(ExtractUploadStatus.AutomaticValidationSucceeded);
        upload.QualityReportUrl.Should().Be(QualityReportUrl);

        var queueItem = ExtractsDbContext.DataValidationQueue.Single(x => x.UploadId == migrateRoadNetworkSqsRequest.UploadId.ToGuid());
        queueItem.Completed.Should().BeTrue();

        TicketingMock.Verify(x => x.Pending(migrateRoadNetworkSqsRequest.TicketId, It.IsAny<TicketResult>(), It.IsAny<CancellationToken>()), Times.Once);
        _mediatorMock.Verify(x => x.Send(It.IsAny<MigrateRoadNetworkSqsRequest>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task WhenAutomaticallyRejected_ThenPollingStops()
    {
        // Arrange
        var migrateRoadNetworkSqsRequest = await AddDelivery();
        PollDeliveryReturns(ValidationResult.AutomaticallyRejected);

        // Act
        await RunAsync();

        // Assert: an automatic rejection is not reopened by Datavalidatie, so there is nothing left to wait for.
        var queueItem = ExtractsDbContext.DataValidationQueue.Single(x => x.UploadId == migrateRoadNetworkSqsRequest.UploadId.ToGuid());
        queueItem.Completed.Should().BeTrue();

        TicketingMock.Verify(x => x.Error(migrateRoadNetworkSqsRequest.TicketId, It.IsAny<TicketError>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(false)] // asking for a new upload URL already clears the latest upload of the extract
    [InlineData(true)] // and the new upload takes its place once it has landed
    public async Task WhenANewUploadWasStarted_ThenPollingStops(bool theNewUploadHasLanded)
    {
        // Arrange: the uploader did not wait for the rejected delivery to be reopened but started a new upload instead.
        var migrateRoadNetworkSqsRequest = await AddDelivery(
            uploadStatus: ExtractUploadStatus.ManualValidationFailed,
            rejectedOn: DateTimeOffset.UtcNow.AddHours(-1));
        await SetLatestUploadOfTheExtract(migrateRoadNetworkSqsRequest, theNewUploadHasLanded ? Guid.NewGuid() : null);
        PollDeliveryReturns(ValidationResult.Approved);

        // Act
        await RunAsync();

        // Assert: the delivery behind the previous upload no longer interests anyone, so it is not even polled.
        var queueItem = ExtractsDbContext.DataValidationQueue.Single(x => x.UploadId == migrateRoadNetworkSqsRequest.UploadId.ToGuid());
        queueItem.Completed.Should().BeTrue();

        DataValidationApiClientMock.Verify(x => x.PollDeliveryAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _mediatorMock.Verify(x => x.Send(It.IsAny<MigrateRoadNetworkSqsRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData("gischecks")]
    [InlineData("topochecks")]
    [InlineData("semiautomaticchecks")]
    public async Task WhenAManualStageWasNotPickedUpByTheFastPolling_ThenAutomaticValidationSucceededIsReported(string manualStage)
    {
        // Arrange: the fast polling gave up - it ran into its ten minute limit, or Datavalidatie was having trouble and
        // it failed - before the delivery reached its first manual stage, so the upload is still sitting on Processing.
        var migrateRoadNetworkSqsRequest = await AddDelivery(uploadStatus: ExtractUploadStatus.Processing);
        PollDeliveryIsInProgress(ValidationJobStatus.Processing, manualStage);

        // Act
        await RunAsync();

        // Assert: the automatic checks are through, so the upload and its ticket are moved on here instead. There is no
        // outcome yet, so we keep polling and the migrate request is not sent.
        var upload = ExtractsDbContext.ExtractUploads.Single(x => x.UploadId == migrateRoadNetworkSqsRequest.UploadId.ToGuid());
        upload.Status.Should().Be(ExtractUploadStatus.AutomaticValidationSucceeded);

        var queueItem = ExtractsDbContext.DataValidationQueue.Single(x => x.UploadId == migrateRoadNetworkSqsRequest.UploadId.ToGuid());
        queueItem.Completed.Should().BeFalse();

        TicketingMock.Verify(x => x.Pending(migrateRoadNetworkSqsRequest.TicketId, It.IsAny<TicketResult>(), It.IsAny<CancellationToken>()), Times.Once);
        _mediatorMock.Verify(x => x.Send(It.IsAny<MigrateRoadNetworkSqsRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task WhenAManualStageWasAlreadyPickedUpByTheFastPolling_ThenItIsNotReportedAgain()
    {
        // Arrange: the fast polling got there first and already moved the upload on.
        var migrateRoadNetworkSqsRequest = await AddDelivery(uploadStatus: ExtractUploadStatus.AutomaticValidationSucceeded);
        PollDeliveryIsInProgress(ValidationJobStatus.Processing, "gischecks");

        // Act: and the hourly job keeps running while Datavalidatie does the manual checks.
        await RunAsync();
        await RunAsync();

        // Assert: the uploader is not told the same thing over and over.
        var upload = ExtractsDbContext.ExtractUploads.Single(x => x.UploadId == migrateRoadNetworkSqsRequest.UploadId.ToGuid());
        upload.Status.Should().Be(ExtractUploadStatus.AutomaticValidationSucceeded);

        TicketingMock.Verify(x => x.Pending(It.IsAny<Guid>(), It.IsAny<TicketResult>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task WhenAManualStageIsPolledAgain_ThenItIsOnlyReportedOnce()
    {
        // Arrange
        var migrateRoadNetworkSqsRequest = await AddDelivery(uploadStatus: ExtractUploadStatus.Processing);
        PollDeliveryIsInProgress(ValidationJobStatus.Processing, "gischecks");

        // Act
        await RunAsync();
        await RunAsync();

        // Assert: the second run finds the upload moved on and leaves it alone.
        TicketingMock.Verify(x => x.Pending(migrateRoadNetworkSqsRequest.TicketId, It.IsAny<TicketResult>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(ValidationJobStatus.Received, null)]
    [InlineData(ValidationJobStatus.Processing, null)]
    [InlineData(ValidationJobStatus.Processing, "automaticchecks")]
    public async Task WhenTheAutomaticChecksAreNotThroughYet_ThenNothingIsReported(string status, string? stage)
    {
        // Arrange
        var migrateRoadNetworkSqsRequest = await AddDelivery(uploadStatus: ExtractUploadStatus.Processing);
        PollDeliveryIsInProgress(status, stage);

        // Act
        await RunAsync();

        // Assert: there is nothing to report before the delivery reaches a manual stage, so we keep waiting.
        var upload = ExtractsDbContext.ExtractUploads.Single(x => x.UploadId == migrateRoadNetworkSqsRequest.UploadId.ToGuid());
        upload.Status.Should().Be(ExtractUploadStatus.Processing);

        var queueItem = ExtractsDbContext.DataValidationQueue.Single(x => x.UploadId == migrateRoadNetworkSqsRequest.UploadId.ToGuid());
        queueItem.Completed.Should().BeFalse();

        TicketingMock.Verify(x => x.Pending(It.IsAny<Guid>(), It.IsAny<TicketResult>(), It.IsAny<CancellationToken>()), Times.Never);
        _mediatorMock.Verify(x => x.Send(It.IsAny<MigrateRoadNetworkSqsRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task WhenARejectedDeliveryIsBeingProcessedAgain_ThenTheRejectionStands()
    {
        // Arrange: Datavalidatie reopened a delivery it rejected, so it is back in a manual stage.
        var migrateRoadNetworkSqsRequest = await AddDelivery(
            uploadStatus: ExtractUploadStatus.ManualValidationFailed,
            rejectedOn: DateTimeOffset.UtcNow.AddHours(-1));
        PollDeliveryIsInProgress(ValidationJobStatus.Processing, "gischecks");

        // Act
        await RunAsync();

        // Assert: a reopened delivery is put back on its feet when it is approved after all, not while it is being
        // looked at again, so the rejection the uploader was told about stands for now.
        var upload = ExtractsDbContext.ExtractUploads.Single(x => x.UploadId == migrateRoadNetworkSqsRequest.UploadId.ToGuid());
        upload.Status.Should().Be(ExtractUploadStatus.ManualValidationFailed);

        TicketingMock.Verify(x => x.Pending(It.IsAny<Guid>(), It.IsAny<TicketResult>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(ValidationResult.Approved, 0)]
    [InlineData(ValidationResult.Approved, 2)]
    [InlineData(ValidationResult.ApprovedWithRemarks, 0)]
    [InlineData(ValidationResult.ApprovedWithRemarks, 2)]
    [InlineData(ValidationResult.Rejected, 0)]
    [InlineData(ValidationResult.Rejected, 2)]
    [InlineData(ValidationResult.AutomaticallyRejected, 0)]
    [InlineData(ValidationResult.AutomaticallyRejected, 2)]
    public async Task WhenProcessedWithoutExactlyOneQualityReport_ThenNothingIsReportedAndPollingContinues(string validationResult, int qualityReportCount)
    {
        // Arrange: Datavalidatie processed the delivery but did not hand over exactly one quality report.
        var migrateRoadNetworkSqsRequest = await AddDelivery();
        PollDeliveryReturns(validationResult, qualityReportCount);

        // Act
        await RunAsync();

        // Assert: the outcome is not acted upon without exactly one quality report, so the delivery stays in the queue to be polled again.
        var upload = ExtractsDbContext.ExtractUploads.Single(x => x.UploadId == migrateRoadNetworkSqsRequest.UploadId.ToGuid());
        upload.Status.Should().Be(ExtractUploadStatus.AutomaticValidationSucceeded);
        upload.QualityReportUrl.Should().BeNull();

        var queueItem = ExtractsDbContext.DataValidationQueue.Single(x => x.UploadId == migrateRoadNetworkSqsRequest.UploadId.ToGuid());
        queueItem.Completed.Should().BeFalse();
        queueItem.RejectedOn.Should().BeNull();

        TicketingMock.Verify(x => x.Error(It.IsAny<Guid>(), It.IsAny<TicketError>(), It.IsAny<CancellationToken>()), Times.Never);
        _mediatorMock.Verify(x => x.Send(It.IsAny<MigrateRoadNetworkSqsRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task WhenTheQualityReportArrivesLater_ThenTheNextRunPicksTheDeliveryUp()
    {
        // Arrange
        var migrateRoadNetworkSqsRequest = await AddDelivery();
        PollDeliveryReturns(ValidationResult.Approved, qualityReportCount: 0);
        await RunAsync();

        // Act: the next run finds the quality report.
        PollDeliveryReturns(ValidationResult.Approved);
        await RunAsync();

        // Assert
        var upload = ExtractsDbContext.ExtractUploads.Single(x => x.UploadId == migrateRoadNetworkSqsRequest.UploadId.ToGuid());
        upload.QualityReportUrl.Should().Be(QualityReportUrl);

        var queueItem = ExtractsDbContext.DataValidationQueue.Single(x => x.UploadId == migrateRoadNetworkSqsRequest.UploadId.ToGuid());
        queueItem.Completed.Should().BeTrue();

        _mediatorMock.Verify(x => x.Send(It.IsAny<MigrateRoadNetworkSqsRequest>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task WhenApproved_ThenTheExtractIsApproved()
    {
        // Arrange
        var migrateRoadNetworkSqsRequest = await AddDelivery();
        PollDeliveryReturns(ValidationResult.Approved);

        // Act
        await RunAsync();

        // Assert
        ExtractApproved(migrateRoadNetworkSqsRequest).Should().BeTrue();
    }

    [Fact]
    public async Task WhenApprovedAfterARejection_ThenTheExtractIsApproved()
    {
        // Arrange
        var migrateRoadNetworkSqsRequest = await AddDelivery(
            uploadStatus: ExtractUploadStatus.ManualValidationFailed,
            rejectedOn: DateTimeOffset.UtcNow.AddHours(-1));
        PollDeliveryReturns(ValidationResult.Approved);

        // Act
        await RunAsync();

        // Assert
        ExtractApproved(migrateRoadNetworkSqsRequest).Should().BeTrue();
    }

    // A rejection is not an approval, and it is not a disapproval of the extract either: the extract is left as it was.
    [Theory]
    [InlineData(ValidationResult.Rejected)]
    [InlineData(ValidationResult.AutomaticallyRejected)]
    public async Task WhenRejected_ThenTheExtractIsNotApproved(string validationResult)
    {
        // Arrange
        var migrateRoadNetworkSqsRequest = await AddDelivery();
        PollDeliveryReturns(validationResult);

        // Act
        await RunAsync();

        // Assert
        ExtractApproved(migrateRoadNetworkSqsRequest).Should().BeNull();
    }

    // An extract that was approved stays approved: a later upload for it that fails the manual validation does not
    // take the approval back.
    [Theory]
    [InlineData(ValidationResult.Rejected)]
    [InlineData(ValidationResult.AutomaticallyRejected)]
    public async Task WhenRejectedForAnExtractThatWasApprovedBefore_ThenTheExtractStaysApproved(string validationResult)
    {
        // Arrange
        var migrateRoadNetworkSqsRequest = await AddDelivery(extractApproved: true);
        PollDeliveryReturns(validationResult);

        // Act
        await RunAsync();

        // Assert
        var upload = ExtractsDbContext.ExtractUploads.Single(x => x.UploadId == migrateRoadNetworkSqsRequest.UploadId.ToGuid());
        upload.Status.Should().Be(ExtractUploadStatus.ManualValidationFailed);

        ExtractApproved(migrateRoadNetworkSqsRequest).Should().BeTrue();
    }

    private bool? ExtractApproved(MigrateRoadNetworkSqsRequest migrateRoadNetworkSqsRequest)
    {
        return ExtractsDbContext.ExtractDownloads.Single(x => x.DownloadId == migrateRoadNetworkSqsRequest.DownloadId.ToGuid()).Approved;
    }

    private async Task<MigrateRoadNetworkSqsRequest> AddDelivery(
        ExtractUploadStatus uploadStatus = ExtractUploadStatus.AutomaticValidationSucceeded,
        DateTimeOffset? rejectedOn = null,
        bool? extractApproved = null)
    {
        var migrateRoadNetworkSqsRequest = ObjectProvider.Create<MigrateRoadNetworkSqsRequest>();

        ExtractsDbContext.ExtractDownloads.Add(new ExtractDownload
        {
            DownloadId = migrateRoadNetworkSqsRequest.DownloadId.ToGuid(),
            ExtractRequestId = ObjectProvider.Create<string>(),
            Contour = Polygon.Empty,
            RequestedOn = DateTimeOffset.Now,
            LatestUploadId = migrateRoadNetworkSqsRequest.UploadId.ToGuid(),
            Approved = extractApproved
        });
        ExtractsDbContext.ExtractUploads.Add(new ExtractUpload
        {
            UploadId = migrateRoadNetworkSqsRequest.UploadId.ToGuid(),
            DownloadId = migrateRoadNetworkSqsRequest.DownloadId.ToGuid(),
            Status = uploadStatus,
            TicketId = migrateRoadNetworkSqsRequest.TicketId,
            UploadedOn = DateTimeOffset.Now
        });
        ExtractsDbContext.DataValidationQueue.Add(new DataValidationQueueItem
        {
            UploadId = migrateRoadNetworkSqsRequest.UploadId.ToGuid(),
            DataValidationId = "delivery-1",
            SqsRequestJson = _serializer.Serialize(migrateRoadNetworkSqsRequest),
            Completed = false,
            RejectedOn = rejectedOn
        });
        await ExtractsDbContext.SaveChangesAsync();

        return migrateRoadNetworkSqsRequest;
    }

    private async Task SetLatestUploadOfTheExtract(MigrateRoadNetworkSqsRequest migrateRoadNetworkSqsRequest, Guid? latestUploadId)
    {
        var extractDownload = ExtractsDbContext.ExtractDownloads.Single(x => x.DownloadId == migrateRoadNetworkSqsRequest.DownloadId.ToGuid());
        extractDownload.LatestUploadId = latestUploadId;
        await ExtractsDbContext.SaveChangesAsync();
    }

    private void PollDeliveryIsInProgress(string status, string? stage)
    {
        DataValidationApiClientMock
            .Setup(x => x.PollDeliveryAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PollDeliveryResponse(status, string.Empty, stage, ValidationResult.NotYetAvailable, null));
    }

    private void PollDeliveryReturns(string validationResult, int qualityReportCount = 1)
    {
        DataValidationApiClientMock
            .Setup(x => x.PollDeliveryAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PollDeliveryResponse(ValidationJobStatus.Processed, string.Empty, null, validationResult, null));
        DataValidationApiClientMock
            .Setup(x => x.GetDeliveryArtifactsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new GetDeliveryArtifactsResponse(Enumerable.Repeat(new DeliveryArtifact(DeliveryArtifactType.QualityReport, QualityReportUrl), qualityReportCount).ToList()));
    }

    private async Task RunAsync()
    {
        var service = new DataValidationPollingService(
            ExtractsDbContext,
            DataValidationApiClientMock.Object,
            _mediatorMock.Object,
            _serializer,
            TicketingMock.Object,
            new UseDataValidationFeatureToggle(true),
            new NullLoggerFactory());

        await service.RunAsync(CancellationToken.None);
    }
}
