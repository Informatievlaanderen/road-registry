namespace RoadRegistry.BackOffice.Api.Infrastructure.Options
{
    public class JobsBucketOptions
    {
        public const string ConfigKey = "JobsBucket";

        public string BucketName { get; set; }
        public int UrlExpirationInMinutes { get; set; }

        // The portal uploads the file the moment it receives the upload url, so a job that has not received a file
        // within these minutes never will: it no longer counts as an upload in progress for its extract.
        public int PendingUploadTimeoutInMinutes { get; set; } = 5;

        // The largest file S3 accepts on an upload url. The portal stops at 28 MB; this leaves room for a client of
        // the API that sends more.
        public long MaxUploadSizeInBytes { get; set; } = 100L * 1024 * 1024;
    }
}
