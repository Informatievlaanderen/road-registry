namespace RoadRegistry.Jobs.Processor
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.IO.Compression;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using BackOffice;
    using BackOffice.Abstractions;
    using BackOffice.Abstractions.Exceptions;
    using BackOffice.Abstractions.Jobs;
    using BackOffice.Abstractions.Uploads;
    using BackOffice.Exceptions;
    using BackOffice.Extracts;
    using BackOffice.Handlers.Sqs.Extracts;
    using BackOffice.Uploads;
    using Be.Vlaanderen.Basisregisters.BlobStore;
    using Be.Vlaanderen.Basisregisters.GrAr.Provenance;
    using Extensions;
    using Extracts;
    using Extracts.DutchTranslations;
    using Extracts.Infrastructure.Extensions;
    using Extracts.Schema;
    using Extracts.Uploads;
    using FluentValidation;
    using FluentValidation.Results;
    using MediatR;
    using Microsoft.EntityFrameworkCore;
    using Microsoft.Extensions.Hosting;
    using Microsoft.Extensions.Logging;
    using RoadRegistry.Infrastructure;
    using RoadRegistry.Infrastructure.DutchTranslations;
    using TicketingService.Abstractions;
    using ValueObjects.ProblemCodes;
    using ValueObjects.Problems;
    using JobsProcessorOptions = Infrastructure.Options.JobsProcessorOptions;
    using Task = System.Threading.Tasks.Task;

    public sealed class JobsProcessor : BackgroundService
    {
        private readonly RoadNetworkUploadsBlobClient _uploadsBlobClient;
        private readonly ExtractsDbContext _extractsDbContext;
        private readonly IExtractRequestCleaner _extractRequestCleaner;
        private readonly JobsProcessorOptions _uploadProcessorOptions;
        private readonly JobsContext _jobsContext;
        private readonly ITicketing _ticketing;
        private readonly RoadNetworkJobsBlobClient _jobsBlobClient;
        private readonly IMediator _mediator;
        private readonly ILogger<JobsProcessor> _logger;
        private readonly IHostApplicationLifetime _hostApplicationLifetime;

        public JobsProcessor(
            JobsProcessorOptions hostOptions,
            JobsContext jobsContext,
            ITicketing ticketing,
            RoadNetworkJobsBlobClient blobClient,
            IMediator mediator,
            IExtractRequestCleaner extractRequestCleaner,
            RoadNetworkUploadsBlobClient uploadsBlobClient,
            ExtractsDbContext extractsDbContext,
            ILoggerFactory loggerFactory,
            IHostApplicationLifetime hostApplicationLifetime)
        {
            _uploadProcessorOptions = hostOptions.ThrowIfNull();
            _jobsContext = jobsContext.ThrowIfNull();
            _ticketing = ticketing.ThrowIfNull();
            _jobsBlobClient = blobClient.ThrowIfNull();
            _mediator = mediator.ThrowIfNull();
            _extractRequestCleaner = extractRequestCleaner.ThrowIfNull();
            _uploadsBlobClient = uploadsBlobClient;
            _extractsDbContext = extractsDbContext;
            _logger = loggerFactory.ThrowIfNull().CreateLogger<JobsProcessor>();
            _hostApplicationLifetime = hostApplicationLifetime.ThrowIfNull();
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                await ProcessJobs(stoppingToken);
                await _extractRequestCleaner.CloseOldExtracts(stoppingToken);

                if (!_uploadProcessorOptions.AlwaysRunning)
                {
                    _hostApplicationLifetime.StopApplication();
                    return;
                }

                Thread.Sleep(TimeSpan.FromSeconds(_uploadProcessorOptions.ConsumerDelaySeconds));
            }
        }

        private async Task<ICollection<Job>> GetJobsReadyToBeProcessed(CancellationToken cancellationToken)
        {
            return await _jobsContext.Jobs
                .Where(x => x.Status == JobStatus.Created && x.TicketId != Guid.Empty)
                .OrderBy(x => x.Created)
                .ToListAsync(cancellationToken);
        }

        private async Task ProcessJobs(CancellationToken stoppingToken)
        {
            var jobs = await GetJobsReadyToBeProcessed(stoppingToken);

            foreach (var job in jobs)
            {
                try
                {
                    try
                    {
                        if (job.IsExpired(TimeSpan.FromMinutes(_uploadProcessorOptions.MaxJobLifeTimeInMinutes)))
                        {
                            await CancelJob(job, stoppingToken);
                            continue;
                        }

                        var blob = await GetBlobObject(job, stoppingToken);
                        if (blob is null)
                        {
                            continue;
                        }

                        try
                        {
                            await _ticketing.Pending(job.TicketId, cancellationToken: stoppingToken);
                            await UpdateJobStatus(job, JobStatus.Processing, stoppingToken);

                            // Send archive to be further processed

                            var request = await BuildRequest(job, blob, stoppingToken);

                            if (request is EndpointRequest endpointRequest)
                            {
                                endpointRequest.ProvenanceData =
                                    new RoadRegistryProvenanceData(Modification.Unknown, job.OperatorName);
                            }

                            await _mediator.Send(request, stoppingToken);

                            await UpdateJobStatus(job, JobStatus.Completed, stoppingToken);
                        }
                        catch (UnsupportedMediaTypeException ex)
                        {
                            if (ex.ContentType is not null)
                            {
                                var problem = new UnsupportedMediaType(ex.ContentType.Value).Translate();
                                throw ToDutchValidationException(problem.ToValidationFailure(WellKnownProblemTranslators.Default), WellKnownProblemTranslators.Default);
                            }

                            throw ToDutchValidationException(ProblemCode.Upload.UnsupportedMediaType, WellKnownProblemTranslators.Default);
                        }
                        catch (DownloadExtractNotFoundException)
                        {
                            throw ToDutchValidationException(ProblemCode.Extract.NotFound, WellKnownProblemTranslators.Default);
                        }
                        catch (ExtractDownloadNotFoundException)
                        {
                            throw ToDutchValidationException(ProblemCode.Extract.NotFound, WellKnownProblemTranslators.Default);
                        }
                        catch (ExtractRequestMarkedInformativeException)
                        {
                            throw ToDutchValidationException(ProblemCode.Upload.UploadNotAllowedForInformativeExtract, WellKnownProblemTranslators.Default);
                        }
                        catch (ExtractZipArchiveWriterVersionNotSupportedException)
                        {
                            throw ToDutchValidationException(ProblemCode.Upload.UploadNotAllowedForObsoleteExtractVersion, WellKnownProblemTranslators.Default);
                        }
                        catch (CanNotUploadRoadNetworkExtractChangesArchiveForSupersededDownloadException)
                        {
                            throw ToDutchValidationException(ProblemCode.Upload.CanNotUploadRoadNetworkExtractChangesArchiveForSupersededDownload, WellKnownProblemTranslators.Default);
                        }
                        catch (CanNotUploadRoadNetworkExtractChangesArchiveForSameDownloadMoreThanOnceException)
                        {
                            throw ToDutchValidationException(ProblemCode.Upload.CanNotUploadRoadNetworkExtractChangesArchiveForSameDownloadMoreThanOnce, WellKnownProblemTranslators.Default);
                        }
                        catch (ZipArchiveValidationException ex)
                        {
                            throw ex.ToDutchValidationException(FileProblemTranslator.DomainV1);
                        }
                        finally
                        {
                            await _jobsBlobClient.DeleteBlobAsync(blob.Name, stoppingToken);
                        }
                    }
                    catch (ValidationException)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, $"Unexpected exception for job '{job.Id}'");
                        throw ToDutchValidationException(ProblemCode.Upload.UnexpectedError, WellKnownProblemTranslators.Default);
                    }
                }
                catch (ValidationException ex)
                {
                    await _ticketing.Error(job.TicketId, new TicketError(ex.Errors.Select(x => new TicketError(x.ErrorMessage, $"{x.PropertyName}_{x.ErrorCode}".Trim().Trim('_'))).ToArray()), stoppingToken);
                    await FailRegisteredUpload(job, stoppingToken);
                    await UpdateJobStatus(job, JobStatus.Error, stoppingToken);
                }
            }
        }

        private DutchValidationException ToDutchValidationException(ProblemCode problemCode, IProblemTranslator translator)
        {
            return ToDutchValidationException(new ValidationFailure
            {
                PropertyName = string.Empty,
                ErrorCode = problemCode
            }, translator);
        }

        private DutchValidationException ToDutchValidationException(ValidationFailure validationFailure, IProblemTranslator translator)
        {
            return new ValidationException([
                validationFailure
            ]).TranslateToDutch(translator);
        }

        private async Task CancelJob(Job job, CancellationToken stoppingToken)
        {
            await _ticketing.Complete(
                job.TicketId,
                new TicketResult(new { JobStatus = "Cancelled" }),
                stoppingToken);

            await UpdateJobStatus(job, JobStatus.Cancelled, stoppingToken);

            _logger.LogWarning("Cancelled expired job '{jobId}'.", job.Id);
        }

        // The job is completed once the upload has been handed to the lambda, and the lambda only registers the upload
        // some time later. Registering it here, before handing it over, leaves no moment in which neither the job nor
        // the upload tells the API that an upload is on its way for this extract. The lambda picks up the registered
        // upload as it finds it.
        private async Task RegisterUpload(ExtractDownload extractDownload, UploadId uploadId, Guid ticketId, CancellationToken cancellationToken)
        {
            var uploadedOn = DateTimeOffset.UtcNow;

            _extractsDbContext.ExtractUploads.Add(new ExtractUpload
            {
                UploadId = uploadId,
                DownloadId = extractDownload.DownloadId,
                UploadedOn = uploadedOn,
                Status = ExtractUploadStatus.Processing,
                TicketId = ticketId
            });
            _extractsDbContext.ExtractUploadStatusHistory.Add(new ExtractUploadStatusHistory
            {
                UploadId = uploadId,
                Status = ExtractUploadStatus.Processing,
                Timestamp = uploadedOn
            });
            extractDownload.LatestUploadId = uploadId;

            try
            {
                await _extractsDbContext.SaveChangesAsync(cancellationToken);
            }
            catch
            {
                // The context lives on for the next jobs, which must not try to save this registration all over again.
                _extractsDbContext.ChangeTracker.Clear();
                throw;
            }
        }

        // An upload registered for a job that then failed to be handed over would otherwise stay Processing for good,
        // and with it block every next upload for its extract.
        private async Task FailRegisteredUpload(Job job, CancellationToken cancellationToken)
        {
            var uploadIds = await _extractsDbContext.ExtractUploads
                .Where(x => x.TicketId == job.TicketId && x.Status == ExtractUploadStatus.Processing)
                .Select(x => x.UploadId)
                .ToListAsync(cancellationToken);

            foreach (var uploadId in uploadIds)
            {
                await _extractsDbContext.AutomaticValidationFailedAsync(new UploadId(uploadId), cancellationToken);
            }
        }

        private async Task<object> BuildRequest(Job job, BlobObject blob, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();

            await using var readonlyBlobStream = await blob.OpenAsync(cancellationToken);
            var writeableBlobStream = await readonlyBlobStream.CopyToNewMemoryStreamAsync(cancellationToken);

            switch (job.UploadType)
            {
                case UploadType.Uploads:
                {
                    return new UploadExtractRequest(new UploadExtractArchiveRequest(blob.Name, writeableBlobStream, blob.ContentType), job.TicketId);
                }
                case UploadType.Extracts:
                {
                    if (job.DownloadId is null)
                    {
                        throw ToDutchValidationException(ProblemCode.Upload.DownloadIdIsRequired, WellKnownProblemTranslators.Default);
                    }

                    return new BackOffice.Abstractions.Extracts.UploadExtractRequest(new DownloadId(job.DownloadId.Value), new UploadExtractArchiveRequest(blob.Name, writeableBlobStream, blob.ContentType), job.TicketId);
                }
                case UploadType.ExtractsV2:
                {
                    if (job.DownloadId is null)
                    {
                        throw ToDutchValidationException(ProblemCode.Extract.DownloadIdIsRequired, WellKnownProblemTranslators.Default);
                    }

                    _logger.LogInformation("Malware found: {Malware}", blob.MalwareFound());
                    ThrowIfNotAZipArchive(blob, writeableBlobStream);

                    var uploadId = new UploadId(Guid.NewGuid());
                    var fileNames = blob.Metadata
                        .Where(pair => pair.Key == new MetadataKey(WellKnownBlobMetadataKeys.FileName))
                        .Select(x => x.Value)
                        .ToArray();
                    var fileName = fileNames.Length == 1 ? fileNames.Single() : $"{uploadId}.zip";
                    var metadata = Metadata.None.Add(new KeyValuePair<MetadataKey, string>(new MetadataKey(WellKnownBlobMetadataKeys.FileName), fileName));

                    var malwareScanStatus = blob.Metadata.Single(x => x.Key == new MetadataKey(WellKnownBlobMetadataKeys.MalwareScanStatus)).Value;
                    metadata = metadata.Add(new KeyValuePair<MetadataKey, string>(new MetadataKey(WellKnownBlobMetadataKeys.MalwareScanStatus) ,malwareScanStatus));
                    var malwareScanThreat = blob.Metadata.Where(x => x.Key == new MetadataKey(WellKnownBlobMetadataKeys.MalwareScanThreat)).Select(x => x.Value).SingleOrDefault();
                    metadata = metadata.Add(new KeyValuePair<MetadataKey, string>(new MetadataKey(WellKnownBlobMetadataKeys.MalwareScanThreat), malwareScanThreat ?? string.Empty));

                    await _uploadsBlobClient.CreateBlobAsync(
                        new BlobName(uploadId.ToString()),
                        metadata,
                        blob.ContentType,
                        blob.MalwareFound() ? new MemoryStream() : writeableBlobStream,
                        cancellationToken
                    );

                    var extractDownload = await _extractsDbContext.ExtractDownloads
                        .SingleAsync(x => x.DownloadId == job.DownloadId.Value, cancellationToken);
                    var extractRequestId = ExtractRequestId.FromString(extractDownload.ExtractRequestId);

                    if (blob.MalwareFound())
                    {
                        _logger.LogError("Malware found in blob '{Blob}' for download id '{DownloadId}'.", blob.Name, extractDownload.DownloadId.ToString("N"));
                    }

                    return new UploadExtractSqsRequest
                    {
                        TicketId = job.TicketId,
                        DownloadId = new DownloadId(job.DownloadId.Value),
                        UploadId = uploadId,
                        ExtractRequestId = extractRequestId,
                        ProvenanceData = new RoadRegistryProvenanceData(operatorName: job.OperatorName)
                    };
                }
                case UploadType.Inwinning:
                {
                    var (uploadId, extractDownload, extractRequest) = await StashDomainV2Upload(job, blob, writeableBlobStream, cancellationToken);

                    await RegisterUpload(extractDownload, uploadId, job.TicketId, cancellationToken);

                    return new UploadInwinningExtractSqsRequest
                    {
                        TicketId = job.TicketId,
                        DownloadId = new DownloadId(job.DownloadId!.Value),
                        UploadId = uploadId,
                        ExtractRequestId = ExtractRequestId.FromString(extractDownload.ExtractRequestId),
                        DryRun = job.DryRun,
                        ProvenanceData = new RoadRegistryProvenanceData(operatorName: job.OperatorName, reason: extractRequest.Description),
                    };
                }
                // A delivery for an extract in the hernieuwde datamodel: read with the DomainV2 feature compare and
                // turned into a change to the road network. The archive is built by the DomainV2 writers, so whatever
                // the bijwerker added next to those files is dropped before the delivery is looked at.
                case UploadType.DomainV2:
                {
                    var (uploadId, extractDownload, extractRequest) = await StashDomainV2Upload(job, blob, writeableBlobStream, cancellationToken);

                    return new UploadExtractSqsRequestV2
                    {
                        TicketId = job.TicketId,
                        DownloadId = new DownloadId(job.DownloadId!.Value),
                        UploadId = uploadId,
                        ExtractRequestId = ExtractRequestId.FromString(extractDownload.ExtractRequestId),
                        SendFailedEmail = extractRequest.ExternalRequestId is not null,
                        ProvenanceData = new RoadRegistryProvenanceData(operatorName: job.OperatorName, reason: extractRequest.Description)
                    };
                }
                default:
                    throw new NotSupportedException($"{nameof(UploadType)} {job.UploadType} is not supported.");
            }
        }

        // What the two DomainV2 upload flows do before they part ways: stash the delivery under a fresh upload id,
        // keeping the malware scan verdict alongside it, and look up the download and request it belongs to.
        private async Task<(UploadId UploadId, ExtractDownload Download, ExtractRequest Request)> StashDomainV2Upload(
            Job job,
            BlobObject blob,
            Stream writeableBlobStream,
            CancellationToken cancellationToken)
        {
            if (job.DownloadId is null)
            {
                throw ToDutchValidationException(ProblemCode.Extract.DownloadIdIsRequired, WellKnownProblemTranslators.Default);
            }

            _logger.LogInformation("Malware found: {Malware}", blob.MalwareFound());
            ThrowIfNotAZipArchive(blob, writeableBlobStream);

            var uploadId = new UploadId(Guid.NewGuid());
            var fileNames = blob.Metadata
                .Where(pair => pair.Key == new MetadataKey(WellKnownBlobMetadataKeys.FileName))
                .Select(x => x.Value)
                .ToArray();
            var fileName = fileNames.Length == 1 ? fileNames.Single() : $"{uploadId}.zip";
            var metadata = Metadata.None.Add(new KeyValuePair<MetadataKey, string>(new MetadataKey(WellKnownBlobMetadataKeys.FileName), fileName));

            var malwareScanStatus = blob.Metadata.Single(x => x.Key == new MetadataKey(WellKnownBlobMetadataKeys.MalwareScanStatus)).Value;
            metadata = metadata.Add(new KeyValuePair<MetadataKey, string>(new MetadataKey(WellKnownBlobMetadataKeys.MalwareScanStatus), malwareScanStatus));
            var malwareScanThreat = blob.Metadata.Where(x => x.Key == new MetadataKey(WellKnownBlobMetadataKeys.MalwareScanThreat)).Select(x => x.Value).SingleOrDefault();
            metadata = metadata.Add(new KeyValuePair<MetadataKey, string>(new MetadataKey(WellKnownBlobMetadataKeys.MalwareScanThreat), malwareScanThreat ?? string.Empty));

            RemoveUnknownFilesForDomainV2(writeableBlobStream);

            writeableBlobStream.Position = 0;
            await _uploadsBlobClient.CreateBlobAsync(
                new BlobName(uploadId.ToString()),
                metadata,
                blob.ContentType,
                blob.MalwareFound() ? new MemoryStream() : writeableBlobStream,
                cancellationToken
            );

            var extractDownload = await _extractsDbContext.ExtractDownloads
                .SingleAsync(x => x.DownloadId == job.DownloadId.Value, cancellationToken);

            var extractRequest = await _extractsDbContext.ExtractRequests
                .SingleAsync(x => x.ExtractRequestId == extractDownload.ExtractRequestId, cancellationToken);

            if (blob.MalwareFound())
            {
                _logger.LogError("Malware found in blob '{Blob}' for download id '{DownloadId}'.", blob.Name, extractDownload.DownloadId.ToString("N"));
            }

            return (uploadId, extractDownload, extractRequest);
        }

        // Whatever is stashed can be downloaded again by anyone who may see the extract, under a name ending in .zip.
        // A delivery that is not an archive is therefore turned away here, before it is kept, rather than by the
        // lambda that reads it afterwards. One in which malware was found is left to the lambda to report: it is
        // stashed empty.
        private void ThrowIfNotAZipArchive(BlobObject blob, Stream stream)
        {
            if (blob.MalwareFound())
            {
                return;
            }

            try
            {
                stream.Position = 0;
                using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
                _ = archive.Entries.Count;
            }
            catch (InvalidDataException)
            {
                throw ToDutchValidationException(ProblemCode.Extract.CorruptArchive, WellKnownProblemTranslators.Default);
            }
            finally
            {
                stream.Position = 0;
            }
        }

        private void RemoveUnknownFilesForDomainV2(Stream stream)
        {
            try
            {
                using var archive = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true);

                MoveFilesFromSingleSubfolderToRoot(archive);

                var allowedFileNames = Enumerable.Empty<string>()
                    .Concat(new[] { FeatureType.Change }
                        .SelectMany(featureType => new[]
                        {
                            ExtractFileName.Transactiezones.ToDbaseFileName(featureType),
                            ExtractFileName.Transactiezones.ToShapeFileName(featureType),
                            ExtractFileName.Transactiezones.ToShapeIndexFileName(featureType),
                            ExtractFileName.Transactiezones.ToProjectionFileName(featureType),
                            ExtractFileName.Transactiezones.ToCpgFileName(featureType)
                        }))
                    .Concat(new[] { FeatureType.Change, FeatureType.Extract, FeatureType.Integration }
                        .SelectMany(featureType => new[]
                        {
                            ExtractFileName.Wegknoop.ToDbaseFileName(featureType),
                            ExtractFileName.Wegknoop.ToShapeFileName(featureType),
                            ExtractFileName.Wegknoop.ToShapeIndexFileName(featureType),
                            ExtractFileName.Wegknoop.ToProjectionFileName(featureType),
                            ExtractFileName.Wegknoop.ToCpgFileName(featureType),

                            ExtractFileName.Wegsegment.ToDbaseFileName(featureType),
                            ExtractFileName.Wegsegment.ToShapeFileName(featureType),
                            ExtractFileName.Wegsegment.ToShapeIndexFileName(featureType),
                            ExtractFileName.Wegsegment.ToProjectionFileName(featureType),
                            ExtractFileName.Wegsegment.ToCpgFileName(featureType)
                        }))
                    .Concat(new[] { FeatureType.Change, FeatureType.Extract }
                        .SelectMany(featureType => new[]
                        {
                            ExtractFileName.AttEuropweg.ToDbaseFileName(featureType),
                            ExtractFileName.AttNationweg.ToDbaseFileName(featureType),
                            ExtractFileName.RltOgkruising.ToDbaseFileName(featureType),
                        }))
                    .ToArray();

                var entriesToRemove = archive.Entries
                    .Where(x => !allowedFileNames.Contains(x.FullName, StringComparer.InvariantCultureIgnoreCase))
                    .ToArray();
                foreach (var entry in entriesToRemove)
                {
                    entry.Delete();
                }
            }
            catch (InvalidDataException)
            {
                // Do nothing
            }
        }

        private static void MoveFilesFromSingleSubfolderToRoot(ZipArchive archive)
        {
            static string Normalize(string name) => name.Replace('\\', '/');
            static bool IsDirectory(ZipArchiveEntry entry) => Normalize(entry.FullName).EndsWith('/');
            // Folders starting with "__" (e.g. "__MACOSX" added by macOS) are ignored; their files are removed as unknown files afterwards
            static bool IsInIgnoredFolder(ZipArchiveEntry entry) => Normalize(entry.FullName).Split('/').SkipLast(1).Any(folder => folder.StartsWith("__"));

            var fileEntries = archive.Entries
                .Where(entry => !IsDirectory(entry) && !IsInIgnoredFolder(entry))
                .ToArray();
            if (fileEntries.Length == 0)
            {
                return;
            }

            var relativeNames = fileEntries.Select(entry => Normalize(entry.FullName)).ToArray();
            var prefixLength = 0;
            while (true)
            {
                var firstSegments = relativeNames
                    .Select(name => name.Substring(prefixLength))
                    .Select(name => name.IndexOf('/') is var index and > 0 ? name.Substring(0, index + 1) : null)
                    .Distinct()
                    .ToArray();
                if (firstSegments.Length != 1 || firstSegments[0] is null)
                {
                    break;
                }

                prefixLength += firstSegments[0].Length;
            }

            if (prefixLength == 0)
            {
                return;
            }

            for (var i = 0; i < fileEntries.Length; i++)
            {
                var entry = fileEntries[i];
                var movedEntry = archive.CreateEntry(relativeNames[i].Substring(prefixLength));
                movedEntry.LastWriteTime = entry.LastWriteTime;
                using (var source = entry.Open())
                using (var target = movedEntry.Open())
                {
                    source.CopyTo(target);
                }

                entry.Delete();
            }

            foreach (var directoryEntry in archive.Entries.Where(IsDirectory).ToArray())
            {
                directoryEntry.Delete();
            }
        }

        private async Task UpdateJobStatus(Job job, JobStatus status, CancellationToken cancellationToken)
        {
            job.UpdateStatus(status);
            await _jobsContext.SaveChangesAsync(cancellationToken);
        }

        private async Task<BlobObject> GetBlobObject(Job job, CancellationToken cancellationToken)
        {
            try
            {
                var blobName = new BlobName(job.ReceivedBlobName);
                if (!await _jobsBlobClient.BlobExistsAsync(blobName, cancellationToken))
                {
                    throw new BlobNotFoundException(blobName);
                }

                var blobObject = await _jobsBlobClient.GetBlobAsync(blobName, cancellationToken);
                return blobObject;
            }
            catch (BlobNotFoundException)
            {
                _logger.LogError($"No blob found with name '{job.ReceivedBlobName}' for job {job.Id}");
                return null;
            }
        }
    }
}
