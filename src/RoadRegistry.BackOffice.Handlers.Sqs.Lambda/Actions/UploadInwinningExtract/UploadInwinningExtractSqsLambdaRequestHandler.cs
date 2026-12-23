namespace RoadRegistry.BackOffice.Handlers.Sqs.Lambda.Actions.UploadInwinningExtract;

using Be.Vlaanderen.Basisregisters.AggregateSource;
using Be.Vlaanderen.Basisregisters.CommandHandling.Idempotency;
using Be.Vlaanderen.Basisregisters.GrAr.Provenance;
using Be.Vlaanderen.Basisregisters.Sqs.Lambda.Handlers;
using Be.Vlaanderen.Basisregisters.Sqs.Lambda.Infrastructure;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RoadRegistry.BackOffice.Abstractions.Exceptions;
using RoadRegistry.BackOffice.Exceptions;
using RoadRegistry.BackOffice.Extracts;
using RoadRegistry.BackOffice.Handlers.Sqs.Lambda.Infrastructure;
using RoadRegistry.BackOffice.Handlers.Sqs.RoadNetwork;
using RoadRegistry.Extensions;
using RoadRegistry.Extracts;
using RoadRegistry.Extracts.FeatureCompare.Inwinning;
using RoadRegistry.Extracts.FeatureCompare.Inwinning.RoadNode;
using RoadRegistry.Extracts.FeatureCompare.Inwinning.TransactionZone;
using RoadRegistry.Extracts.Schema;
using RoadRegistry.Extracts.Uploads;
using RoadRegistry.Hosts;
using RoadRegistry.Hosts.Infrastructure.Extensions;
using RoadRegistry.Infrastructure.DutchTranslations;
using RoadRegistry.RoadNode.Changes;
using RoadRegistry.ValueObjects.ProblemCodes;
using RoadRegistry.ValueObjects.Problems;
using TicketingService.Abstractions;
using UploadExtract;

public sealed class UploadInwinningExtractSqsLambdaRequestHandler : SqsLambdaHandler<UploadInwinningExtractSqsLambdaRequest>
{
    private readonly ExtractsDbContext _extractsDbContext;
    private readonly IInwinningExtractUploader _inwinningExtractUploader;
    private readonly TransactionZoneFeatureCompareFeatureReader _transactionZoneFeatureCompareFeatureReader;
    private readonly RoadNodeFeatureCompareFeatureReader _roadNodeFeatureCompareFeatureReader;
    private readonly IMediator _mediator;

    public UploadInwinningExtractSqsLambdaRequestHandler(
        SqsLambdaHandlerOptions options,
        ICustomRetryPolicy retryPolicy,
        ITicketing ticketing,
        IIdempotentCommandHandler idempotentCommandHandler,
        IRoadRegistryContext roadRegistryContext,
        ExtractsDbContext extractsDbContext,
        IInwinningExtractUploader inwinningExtractUploader,
        TransactionZoneFeatureCompareFeatureReader transactionZoneFeatureCompareFeatureReader,
        RoadNodeFeatureCompareFeatureReader roadNodeFeatureCompareFeatureReader,
        IMediator mediator,
        ILoggerFactory loggerFactory)
        : base(
            options,
            retryPolicy,
            ticketing,
            idempotentCommandHandler,
            roadRegistryContext,
            loggerFactory.CreateLogger<UploadInwinningExtractSqsLambdaRequestHandler>(),
            TicketingBehavior.Error)
    {
        _extractsDbContext = extractsDbContext;
        _inwinningExtractUploader = inwinningExtractUploader;
        _transactionZoneFeatureCompareFeatureReader = transactionZoneFeatureCompareFeatureReader;
        _roadNodeFeatureCompareFeatureReader = roadNodeFeatureCompareFeatureReader;
        _mediator = mediator;
    }

    protected override async Task<object> InnerHandle(UploadInwinningExtractSqsLambdaRequest request, CancellationToken cancellationToken)
    {
        using var _ = Logger.TimeAction(GetType().Name);

        try
        {
            var inwinningszone = await _extractsDbContext.Inwinningszones.SingleOrDefaultAsync(x => x.DownloadId == request.Request.DownloadId.ToGuid(), cancellationToken);
            using var durationWarning = new InwinningUploadDurationWarning(Logger, GetType().Name, request.Request.DownloadId, request.Request.UploadId, inwinningszone?.NisCode);
            if (inwinningszone is null)
            {
                await FailUploadIfStillProcessing(request.Request.UploadId, cancellationToken);
                throw new InvalidOperationException($"No Inwinningszone found for {request.Request.DownloadId}");
            }

            if (inwinningszone.Completed)
            {
                await FailUploadIfStillProcessing(request.Request.UploadId, cancellationToken);
                throw new InwinningszoneCompletedException(request.Request.DownloadId);
            }

            var ticketId = new TicketId(request.TicketId);
            var zipArchiveMetadata = ZipArchiveMetadata.Empty;
            var translatedChanges = await _inwinningExtractUploader.ProcessUploadAndDetectChanges(
                request.Request.DownloadId,
                request.Request.UploadId,
                ticketId,
                zipArchiveMetadata,
                sendFailedEmail: false,
                beforeFeatureCompare: async archive =>
                {
                    var (transactionZones, problems) = _transactionZoneFeatureCompareFeatureReader.Read(archive, FeatureType.Change, new ZipArchiveFeatureReaderContext(zipArchiveMetadata));
                    problems.ThrowIfError();

                    var extractDownload = await _extractsDbContext.ExtractDownloads.SingleAsync(x => x.DownloadId == request.Request.DownloadId.ToGuid(), cancellationToken);
                    var transactionZone = transactionZones.Single();
                    if (!transactionZone.Attributes.Geometry.Value.EqualsTopologically(extractDownload.Contour))
                    {
                        var error = ExtractFileName.Transactiezones.AtShapeRecord(FeatureType.Change, transactionZone.RecordNumber)
                            .Error(ProblemCode.TransactionZone.HasChanged)
                            .Build();
                        throw new ZipArchiveValidationException(ZipArchiveProblems.Single(error));
                    }
                },
                afterFeatureCompare: (archive, changes) =>
                {
                    var extractRoadNodes = _roadNodeFeatureCompareFeatureReader.Read(archive, FeatureType.Extract, new ZipArchiveFeatureReaderContext(zipArchiveMetadata)).Item1;
                    var actualSchijnknoopIds = extractRoadNodes
                        .Where(x => x.Attributes.Type == RoadNodeTypeV2.Schijnknoop && x.Attributes.RoadNodeId < RoadNodeConstants.InitialTemporarySchijnknoopId)
                        .Select(x => x.Attributes.RoadNodeId!.Value)
                        .ToArray();

                    if (actualSchijnknoopIds.Length == 0)
                    {
                        return Task.CompletedTask;
                    }

                    var removedSchijnknoopIds = changes.OfType<RemoveRoadNodeChange>()
                        .Where(x => actualSchijnknoopIds.Contains(x.RoadNodeId))
                        .Select(x => x.RoadNodeId)
                        .ToArray();
                    var modifiedSchijnknoopIds = changes.OfType<ModifyRoadNodeChange>()
                        .Where(x => actualSchijnknoopIds.Contains(x.RoadNodeId))
                        .Select(x => x.RoadNodeId)
                        .ToArray();

                    // A schijnknoop across the border of the zone that no road of the upload runs to any more is left
                    // for the inwinning of the neighbouring municipality. The feature compare sends nothing for it and
                    // says so, which makes it a decision rather than a schijnknoop that got lost.
                    var schijnknoopIdsLeftForAnotherInwinning = changes.GetRoadNodeIdsLeftForAnotherInwinning()
                        .Where(x => actualSchijnknoopIds.Contains(x))
                        .ToArray();
                    if (schijnknoopIdsLeftForAnotherInwinning.Length > 0)
                    {
                        Logger.LogInformation("Upload inwinning extract (niscode {NisCode}, DownloadId {DownloadId}, UploadId {UploadId}) schijnknopen {RoadNodeIds} are left for another inwinning to collect",
                            inwinningszone.NisCode, request.Request.DownloadId, request.Request.UploadId, string.Join(",", schijnknoopIdsLeftForAnotherInwinning));
                    }

                    var unrecognizedActualSchijnknoopIds = actualSchijnknoopIds
                        .Except(removedSchijnknoopIds)
                        .Except(modifiedSchijnknoopIds)
                        .Except(schijnknoopIdsLeftForAnotherInwinning)
                        .ToArray();

                    if (unrecognizedActualSchijnknoopIds.Any())
                    {
                        // The caller did nothing wrong - this points at FeatureCompare losing a schijnknoop - so it is
                        // logged as an error for us to act on, with the full list. The upload itself is refused as a
                        // validation failure rather than an exception: that ends the ticket and frees the extract for a
                        // next upload, where an exception leaves the ticket pending and the message to be retried.
                        Logger.LogError("BUG: upload inwinning extract (niscode {NisCode}, DownloadId {DownloadId}, UploadId {UploadId}) schijnknopen {RoadNodeIds} are not removed/modified from the extract",
                            inwinningszone.NisCode, request.Request.DownloadId, request.Request.UploadId, string.Join(",", unrecognizedActualSchijnknoopIds));

                        var error = ExtractFileName.Wegknoop.AtDbaseRecord(FeatureType.Extract)
                            .Error(ProblemCode.Upload.InwinningSchijnknopenNotProcessed)
                            .WithParameter(new ProblemParameter("RoadNodeIds", DescribeRoadNodeIds(unrecognizedActualSchijnknoopIds)))
                            .Build();
                        throw new ZipArchiveValidationException(ZipArchiveProblems.Single(error));
                    }

                    return Task.CompletedTask;
                },
                cancellationToken);

            var migrateDryRunRoadNetworkSqsRequest = new MigrateDryRunRoadNetworkSqsRequest
            {
                TicketId = ticketId,
                ProvenanceData = new ProvenanceData(request.Provenance),
                MigrateRoadNetworkSqsRequest = new MigrateRoadNetworkSqsRequest
                {
                    TicketId = ticketId,
                    DownloadId = request.Request.DownloadId,
                    UploadId = request.Request.UploadId,
                    Changes = translatedChanges.Select(ChangeRoadNetworkItem.Create).ToList(),
                    IdenticalRoadSegmentIds = translatedChanges.GetIdenticalRoadSegmentIds(),
                    ProvenanceData = new ProvenanceData(request.Provenance)
                },
                OnlyDryRun = request.Request.DryRun
            };
            await _mediator.Send(migrateDryRunRoadNetworkSqsRequest, cancellationToken);

            return new object();
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, $"Error while processing upload inwinning extract with download id {request.Request.DownloadId}");
            throw;
        }
    }

    // The jobs processor registers the upload as Processing before handing it over. An upload that is refused before
    // it is processed has to say it failed, or it blocks every next upload for its extract.
    private async Task FailUploadIfStillProcessing(UploadId uploadId, CancellationToken cancellationToken)
    {
        if (await _extractsDbContext.HasUploadStatusAsync(uploadId, ExtractUploadStatus.Processing, cancellationToken))
        {
            await _extractsDbContext.AutomaticValidationFailedAsync(uploadId, cancellationToken);
        }
    }

    // The identifiers are named to the caller, so the list is capped to keep the message readable. The full list
    // goes to the log.
    private const int MaximumReportedRoadNodeIds = 20;

    private static string DescribeRoadNodeIds(IReadOnlyCollection<RoadNodeId> roadNodeIds)
    {
        var reported = string.Join(", ", roadNodeIds.Take(MaximumReportedRoadNodeIds));

        return roadNodeIds.Count > MaximumReportedRoadNodeIds
            ? $"{reported} en {roadNodeIds.Count - MaximumReportedRoadNodeIds} andere"
            : reported;
    }

    protected override Task ValidateIfMatchHeaderValue(UploadInwinningExtractSqsLambdaRequest request, CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    protected override TicketError? InnerMapDomainException(DomainException exception, UploadInwinningExtractSqsLambdaRequest request)
    {
        return ConvertToDomainError(exception)?.ToTicketError(WellKnownProblemTranslators.Default)
               ?? base.InnerMapDomainException(exception, request);
    }

    private Error? ConvertToDomainError(DomainException exception)
    {
        return exception switch
        {
            UnsupportedMediaTypeException ex => ex.ContentType is not null ? new UnsupportedMediaType(ex.ContentType.Value) : new UnsupportedMediaType(),
            BlobHasMalwareException => new Error(ProblemCode.Upload.MalwareFound),
            CorruptArchiveException => new Error(ProblemCode.Extract.CorruptArchive),
            ExtractDownloadNotFoundException ex => new ExtractNotFound(ex.DownloadId),
            ExtractRequestMarkedInformativeException => new Error(ProblemCode.Extract.CanNotUploadForInformativeExtract),
            ExtractRequestClosedException => new Error(ProblemCode.Extract.CanNotUploadForClosedExtract),
            InwinningszoneCompletedException => new Error(ProblemCode.Extract.InwinningszoneCompleted),
            CanNotUploadRoadNetworkExtractChangesArchiveForUnknownDownloadException => new Error(ProblemCode.Extract.ExtractHasNotBeenDownloaded),
            CanNotUploadRoadNetworkExtractChangesArchiveForSupersededDownloadException => new Error(ProblemCode.Extract.CanNotUploadForSupersededDownload),
            _ => null
        };
    }
}
