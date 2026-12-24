namespace RoadRegistry.BackOffice.Api.Tests.Handlers.Extracts;

using System.Linq;
using AutoFixture;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NetTopologySuite.Geometries;
using RoadRegistry.BackOffice.Abstractions.Extracts.V2;
using RoadRegistry.BackOffice.Api.Handlers.Extracts;
using RoadRegistry.BackOffice.Api.Tests.Infrastructure;
using RoadRegistry.BackOffice.Exceptions;
using RoadRegistry.Extracts.Schema;
using RoadRegistry.Tests.BackOffice.Scenarios;

public class WhenExtractDetailsRequest
{
    private readonly DbContextBuilder _dbContextBuilder;
    private readonly Fixture _fixture;

    public WhenExtractDetailsRequest(DbContextBuilder dbContextBuilder)
    {
        _dbContextBuilder = dbContextBuilder;
        _fixture = new RoadNetworkTestData().ObjectProvider;
    }

    [Fact]
    public async Task WithValidRequest_ThenResponse()
    {
        var request = new ExtractDetailsRequest(_fixture.Create<DownloadId>());

        var extractRequestId = _fixture.Create<ExtractRequestId>();

        var extractsDbContext = _dbContextBuilder.CreateExtractsDbContext();
        extractsDbContext.ExtractRequests.Add(new ExtractRequest
        {
            ExtractRequestId = extractRequestId,
            Description = _fixture.Create<string>()
        });
        extractsDbContext.ExtractDownloads.Add(new ExtractDownload
        {
            DownloadId = request.DownloadId,
            Contour = Polygon.Empty,
            ExtractRequestId = extractRequestId
        });
        await extractsDbContext.SaveChangesAsync();

        var handler = BuildHandler(extractsDbContext);

        // Act
        var response = await handler.Handle(request, CancellationToken.None);

        // Assert
        response.Should().NotBeNull();
        response.DownloadId.Should().Be(request.DownloadId);
    }

    // The uploader may ask for a new extract for as long as no upload got through the automatic checks. An upload
    // that was refused by them does not count, however many there were.
    [Fact]
    public async Task WithOnlyUploadsThatFailedAutomaticValidation_ThenNoUploadPassedAutomaticValidation()
    {
        var request = new ExtractDetailsRequest(_fixture.Create<DownloadId>());
        var extractsDbContext = _dbContextBuilder.CreateExtractsDbContext();
        GivenExtractDownload(extractsDbContext, request.DownloadId, latestUploadId: GivenUpload(
            extractsDbContext,
            request.DownloadId,
            ExtractUploadStatus.Processing,
            ExtractUploadStatus.AutomaticValidationFailed));
        await extractsDbContext.SaveChangesAsync();

        var response = await BuildHandler(extractsDbContext).Handle(request, CancellationToken.None);

        response.UploadStatus.Should().Be(nameof(ExtractUploadStatus.AutomaticValidationFailed));
        response.HasUploadThatPassedAutomaticValidation.Should().BeFalse();
    }

    // Datavalidatie turned the first upload down and the second one was refused by the automatic checks. The latest
    // upload says nothing got through, but one did, so it has to be read from every upload the download ever had.
    [Fact]
    public async Task WithAnEarlierUploadThatPassedAutomaticValidation_ThenUploadPassedAutomaticValidation()
    {
        var request = new ExtractDetailsRequest(_fixture.Create<DownloadId>());
        var extractsDbContext = _dbContextBuilder.CreateExtractsDbContext();
        GivenUpload(
            extractsDbContext,
            request.DownloadId,
            ExtractUploadStatus.Processing,
            ExtractUploadStatus.AutomaticValidationSucceeded,
            ExtractUploadStatus.ManualValidationFailed);
        GivenExtractDownload(extractsDbContext, request.DownloadId, latestUploadId: GivenUpload(
            extractsDbContext,
            request.DownloadId,
            ExtractUploadStatus.Processing,
            ExtractUploadStatus.AutomaticValidationFailed));
        await extractsDbContext.SaveChangesAsync();

        var response = await BuildHandler(extractsDbContext).Handle(request, CancellationToken.None);

        response.UploadStatus.Should().Be(nameof(ExtractUploadStatus.AutomaticValidationFailed));
        response.HasUploadThatPassedAutomaticValidation.Should().BeTrue();
    }

    // An upload of another download of the same request - the extract that was replaced, for instance - says nothing
    // about this one.
    [Fact]
    public async Task WithAnUploadOfAnotherDownloadThatPassedAutomaticValidation_ThenNoUploadPassedAutomaticValidation()
    {
        var request = new ExtractDetailsRequest(_fixture.Create<DownloadId>());
        var extractsDbContext = _dbContextBuilder.CreateExtractsDbContext();
        GivenUpload(
            extractsDbContext,
            _fixture.Create<DownloadId>(),
            ExtractUploadStatus.Processing,
            ExtractUploadStatus.AutomaticValidationSucceeded);
        GivenExtractDownload(extractsDbContext, request.DownloadId, latestUploadId: null);
        await extractsDbContext.SaveChangesAsync();

        var response = await BuildHandler(extractsDbContext).Handle(request, CancellationToken.None);

        response.HasUploadThatPassedAutomaticValidation.Should().BeFalse();
    }

    [Fact]
    public async Task WithUnknownDownloadId_ThenExtractRequestNotFoundException()
    {
        var request = new ExtractDetailsRequest(_fixture.Create<DownloadId>());

        var extractsDbContext = _dbContextBuilder.CreateExtractsDbContext();
        var handler = BuildHandler(extractsDbContext);

        // Act
        var act = () => handler.Handle(request, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<ExtractRequestNotFoundException>();
    }

    private void GivenExtractDownload(ExtractsDbContext extractsDbContext, DownloadId downloadId, Guid? latestUploadId)
    {
        var extractRequestId = _fixture.Create<ExtractRequestId>();

        extractsDbContext.ExtractRequests.Add(new ExtractRequest
        {
            ExtractRequestId = extractRequestId,
            Description = _fixture.Create<string>()
        });
        extractsDbContext.ExtractDownloads.Add(new ExtractDownload
        {
            DownloadId = downloadId,
            Contour = Polygon.Empty,
            ExtractRequestId = extractRequestId,
            LatestUploadId = latestUploadId
        });
    }

    // The upload ends on the last status given, having gone through the ones before it.
    private Guid GivenUpload(ExtractsDbContext extractsDbContext, DownloadId downloadId, params ExtractUploadStatus[] statuses)
    {
        var uploadId = Guid.NewGuid();
        var uploadedOn = DateTimeOffset.UtcNow;

        extractsDbContext.ExtractUploads.Add(new ExtractUpload
        {
            UploadId = uploadId,
            DownloadId = downloadId,
            UploadedOn = uploadedOn,
            Status = statuses[^1],
            TicketId = Guid.NewGuid()
        });
        extractsDbContext.ExtractUploadStatusHistory.AddRange(statuses.Select((status, index) => new ExtractUploadStatusHistory
        {
            UploadId = uploadId,
            Status = status,
            Timestamp = uploadedOn.AddMinutes(index)
        }));

        return uploadId;
    }

    private ExtractDetailsRequestHandler BuildHandler(ExtractsDbContext dbContext)
    {
        return new ExtractDetailsRequestHandler(
            dbContext,
            new FakeCommandHandlerDispatcher().Dispatcher,
            new NullLogger<ExtractDetailsRequestHandler>());
    }
}
