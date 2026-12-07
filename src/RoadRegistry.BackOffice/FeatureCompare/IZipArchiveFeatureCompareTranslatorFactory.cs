namespace RoadRegistry.BackOffice.FeatureCompare;

using Exceptions;
using RoadRegistry.Extracts;

public interface IZipArchiveFeatureCompareTranslatorFactory
{
    IZipArchiveFeatureCompareTranslator Create(string zipArchiveWriterVersion);
}

public class ZipArchiveFeatureCompareTranslatorFactory : IZipArchiveFeatureCompareTranslatorFactory
{
    private readonly FeatureCompare.V2.ZipArchiveFeatureCompareTranslator _v2;

    public ZipArchiveFeatureCompareTranslatorFactory(FeatureCompare.V2.ZipArchiveFeatureCompareTranslator v2)
    {
        _v2 = v2;
    }

    public IZipArchiveFeatureCompareTranslator Create(string zipArchiveWriterVersion)
    {
        if (zipArchiveWriterVersion == WellKnownZipArchiveWriterVersions.DomainV1_2)
        {
            return _v2;
        }

        throw new ExtractZipArchiveWriterVersionNotSupportedException(zipArchiveWriterVersion);
    }
}
