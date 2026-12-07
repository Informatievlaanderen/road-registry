namespace RoadRegistry.BackOffice.FeatureCompare;

using Exceptions;
using RoadRegistry.Extracts;

public interface IZipArchiveBeforeFeatureCompareValidatorFactory
{
    IZipArchiveBeforeFeatureCompareValidator Create(string zipArchiveWriterVersion);
}

public class ZipArchiveBeforeFeatureCompareValidatorFactory : IZipArchiveBeforeFeatureCompareValidatorFactory
{
    private readonly FeatureCompare.V2.Validation.ZipArchiveBeforeFeatureCompareValidator _validatorV2;

    public ZipArchiveBeforeFeatureCompareValidatorFactory(FeatureCompare.V2.Validation.ZipArchiveBeforeFeatureCompareValidator validatorV2)
    {
        _validatorV2 = validatorV2;
    }

    public IZipArchiveBeforeFeatureCompareValidator Create(string zipArchiveWriterVersion)
    {
        if (zipArchiveWriterVersion == WellKnownZipArchiveWriterVersions.DomainV1_2)
        {
            return _validatorV2;
        }

        throw new ExtractZipArchiveWriterVersionNotSupportedException(zipArchiveWriterVersion);
    }
}
