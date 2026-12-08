namespace RoadRegistry.BackOffice.ZipArchiveWriters.Cleaning;

using Exceptions;
using RoadRegistry.Extracts;

public interface IBeforeFeatureCompareZipArchiveCleanerFactory
{
    IBeforeFeatureCompareZipArchiveCleaner Create(string zipArchiveWriterVersion);
}

public class BeforeFeatureCompareZipArchiveCleanerFactory : IBeforeFeatureCompareZipArchiveCleanerFactory
{
    private readonly V2.BeforeFeatureCompareZipArchiveCleaner _v2;

    public BeforeFeatureCompareZipArchiveCleanerFactory(FileEncoding fileEncoding)
    {
        _v2 = new V2.BeforeFeatureCompareZipArchiveCleaner(fileEncoding);
    }

    public IBeforeFeatureCompareZipArchiveCleaner Create(string zipArchiveWriterVersion)
    {
        if (zipArchiveWriterVersion == WellKnownZipArchiveWriterVersions.DomainV1_2)
        {
            return _v2;
        }

        throw new ExtractZipArchiveWriterVersionNotSupportedException(zipArchiveWriterVersion);
    }
}
