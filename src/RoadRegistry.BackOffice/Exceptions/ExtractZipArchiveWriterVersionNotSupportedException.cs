namespace RoadRegistry.BackOffice.Exceptions;

public sealed class ExtractZipArchiveWriterVersionNotSupportedException : RoadRegistryException
{
    public ExtractZipArchiveWriterVersionNotSupportedException(string zipArchiveWriterVersion)
        : base($"Uploading an extract created with zip archive writer version '{zipArchiveWriterVersion ?? "<null>"}' is no longer supported")
    {
        ZipArchiveWriterVersion = zipArchiveWriterVersion;
    }

    public string ZipArchiveWriterVersion { get; }
}
