namespace RoadRegistry.BackOffice.Handlers.Uploads;

using Abstractions;
using Abstractions.Exceptions;
using Abstractions.Uploads;
using Amazon.S3;
using Amazon.S3.Model;
using BackOffice.Extracts;
using Be.Vlaanderen.Basisregisters.BlobStore;
using Configuration;
using Exceptions;
using FluentValidation;
using FluentValidation.Results;
using Framework;
using Microsoft.Extensions.Logging;
using NodaTime;

public class GetUploadFilePreSignedUrlRequestHandler : EndpointRequestHandler<GetUploadFilePreSignedUrlRequest, GetUploadFilePreSignedUrlResponse>
{
    private readonly RoadNetworkExtractUploadsBlobClient _client;
    private readonly IClock _clock;
    private readonly IAmazonS3 _amazonS3;
    private readonly S3BlobClientOptions _s3BlobClientOptions;
    private readonly S3Options _s3Options;

    public GetUploadFilePreSignedUrlRequestHandler(
        CommandHandlerDispatcher dispatcher,
        RoadNetworkExtractUploadsBlobClient client,
        IClock clock,
        IAmazonS3 amazonS3,
        S3BlobClientOptions s3BlobClientOptions,
        S3Options s3Options,
        ILoggerFactory logger)
        : base(dispatcher, logger.CreateLogger<GetUploadFilePreSignedUrlRequestHandler>())
    {
        _client = client ?? throw new BlobClientNotFoundException(nameof(client));
        _clock = clock;
        _amazonS3 = amazonS3;
        _s3BlobClientOptions = s3BlobClientOptions;
        _s3Options = s3Options;
    }

    protected override async Task<GetUploadFilePreSignedUrlResponse> InnerHandleAsync(GetUploadFilePreSignedUrlRequest request, CancellationToken cancellationToken)
    {
        if (!ArchiveId.Accepts(request.Identifier))
        {
            throw new ValidationException(new[]
            {
                new ValidationFailure(nameof(request.Identifier),
                    $"'{nameof(request.Identifier)}' path parameter cannot be empty and must be less or equal to {ArchiveId.MaxLength} characters.")
            });
        }

        var archiveId = new ArchiveId(request.Identifier);
        var blobName = new BlobName(archiveId.ToString());

        if (!await _client.BlobExistsAsync(blobName, cancellationToken))
        {
            throw new ExtractDownloadNotFoundException(request.Identifier);
        }

        var blob = await _client.GetBlobAsync(blobName, cancellationToken);

        var metadata = blob.Metadata.Where(pair => pair.Key == new MetadataKey(WellKnownBlobMetadataKeys.FileName)).ToArray();
        var fileName = metadata.Length == 1 ? metadata[0].Value : archiveId + ".zip";

        var bucketName = _s3BlobClientOptions.GetBucketName(WellKnownBuckets.UploadsBucket);

        var preSignedUrl = await _amazonS3.GetPreSignedURLAsync(
            new GetPreSignedUrlRequest
            {
                BucketName = bucketName,
                Key = blobName,
                Expires = _clock
                    .GetCurrentInstant()
                    .Plus(Duration.FromSeconds(_s3Options.ExpiresInSeconds))
                    .ToDateTimeUtc(),
                // Makes the browser save the file rather than show it. The name is built here: the one in the
                // metadata of the blob was given by whoever uploaded it, and the identifier by whoever asks.
                ResponseHeaderOverrides = new ResponseHeaderOverrides
                {
                    ContentDisposition = $"attachment; filename=\"{(SafeText.IsIdentifier(archiveId.ToString()) ? archiveId.ToString() : "upload")}.zip\""
                }
            });

        return new GetUploadFilePreSignedUrlResponse(preSignedUrl, fileName);
    }
}
