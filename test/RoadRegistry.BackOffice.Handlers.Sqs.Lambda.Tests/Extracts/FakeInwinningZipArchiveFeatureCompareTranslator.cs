namespace RoadRegistry.BackOffice.Handlers.Sqs.Lambda.Tests.Extracts;

using System.IO.Compression;
using RoadRegistry.Extracts.FeatureCompare.Inwinning;
using RoadRegistry.Extracts.Uploads;

public sealed class FakeInwinningZipArchiveFeatureCompareTranslator : IZipArchiveFeatureCompareTranslator
{
    private readonly TranslatedChanges? _translatedChanges;

    public FakeInwinningZipArchiveFeatureCompareTranslator(TranslatedChanges? translatedChanges = null)
    {
        _translatedChanges = translatedChanges;
    }

    public Task<TranslatedChanges> TranslateAsync(ZipArchive archive, ZipArchiveMetadata zipArchiveMetadata, CancellationToken cancellationToken)
    {
        return Task.FromResult(_translatedChanges ?? TranslatedChanges.Empty);
    }
}
