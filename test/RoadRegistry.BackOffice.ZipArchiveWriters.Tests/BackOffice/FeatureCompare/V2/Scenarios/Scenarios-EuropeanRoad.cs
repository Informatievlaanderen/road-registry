namespace RoadRegistry.BackOffice.ZipArchiveWriters.Tests.BackOffice.FeatureCompare.V2.Scenarios;

using Microsoft.Extensions.Logging;
using RoadRegistry.BackOffice.DutchTranslations;
using RoadRegistry.BackOffice.Exceptions;
using RoadRegistry.BackOffice.FeatureCompare.V2;
using RoadRegistry.BackOffice.Uploads;
using RoadRegistry.Extracts.DutchTranslations;
using RoadRegistry.Extracts.Uploads;
using RoadRegistry.Tests.BackOffice;
using RoadRegistry.Tests.BackOffice.Extracts.V1;
using Xunit.Abstractions;

public class EuropeanRoadScenarios : FeatureCompareTranslatorScenariosBase
{
    public EuropeanRoadScenarios(ITestOutputHelper testOutputHelper, ILogger<ZipArchiveFeatureCompareTranslator> logger)
        : base(testOutputHelper, logger)
    {
    }

    [Fact]
    public async Task RecordsShouldBeUnique()
    {
        string expectedTranslatedProblemMessage = null;

        var zipArchive = new ExtractV1ZipArchiveBuilder()
            .WithChange((builder, context) =>
            {
                builder.TestData.RoadSegment1EuropeanRoadDbaseRecord2.EUNUMMER.Value = builder.TestData.RoadSegment1EuropeanRoadDbaseRecord1.EUNUMMER.Value;

                expectedTranslatedProblemMessage = $"De dbase record 1 met EU_OIDN {builder.TestData.RoadSegment1EuropeanRoadDbaseRecord1.EU_OIDN.Value} heeft hetzelfde WS_OIDN en EUNUMMER als de dbase record 2 met EU_OIDN {builder.TestData.RoadSegment1EuropeanRoadDbaseRecord2.EU_OIDN.Value}.";
            })
            .Build();

        var ex = await Assert.ThrowsAsync<ZipArchiveValidationException>(() => TranslateReturnsExpectedResult(zipArchive, TranslatedChanges.Empty));
        var problem = Assert.Single(ex.Problems);
        Assert.Equal(nameof(DbaseFileProblems.EuropeanRoadNotUnique), problem.Reason);

        Assert.Equal(expectedTranslatedProblemMessage, FileProblemTranslator.DomainV1.Translate(problem.Translate()).Message);
    }

    [Fact]
    public async Task UnknownRoadSegmentShouldGiveProblem()
    {
        var (zipArchive, expected) = new ExtractV1ZipArchiveBuilder()
            .WithChange((builder, context) =>
            {
                // A non-positive id is rejected by RoadSegmentId.Accepts, so the reader reports it as out of range
                // deterministically. (A random "different" id can still be a valid, in-range id matching another
                // segment in the archive, which made this test flaky.)
                builder.TestData.RoadSegment1EuropeanRoadDbaseRecord1.WS_OIDN.Value = -1;
            })
            .BuildWithResult(_ => TranslatedChanges.Empty);

        var ex = await Assert.ThrowsAsync<ZipArchiveValidationException>(() => TranslateReturnsExpectedResult(zipArchive, expected));
        Assert.Contains(ex.Problems, x => x.Reason == nameof(DbaseFileProblems.RoadSegmentIdOutOfRange));
    }

    [Fact]
    public async Task RecordForIntegrationRoadSegmentShouldGiveProblem()
    {
        var (zipArchive, expected) = new ExtractV1ZipArchiveBuilder()
            .WithChange((builder, context) =>
            {
                var integrationRoadSegment = context.Integration.DataSet.RoadSegmentDbaseRecords.First();

                // the extract never holds road numbering of an integration road segment,
                // so accepting this record would register it again on every upload
                var record = builder.CreateRoadSegmentEuropeanRoadDbaseRecord();
                record.WS_OIDN.Value = integrationRoadSegment.WS_OIDN.Value;
                builder.DataSet.EuropeanRoadDbaseRecords.Add(record);
            })
            .BuildWithResult(_ => TranslatedChanges.Empty);

        var ex = await Assert.ThrowsAsync<ZipArchiveValidationException>(() => TranslateReturnsExpectedResult(zipArchive, expected));
        var problem = Assert.Single(ex.Problems);
        Assert.Equal(nameof(DbaseFileProblems.RoadSegmentIsIntegration), problem.Reason);
        Assert.Contains("Integratiedata kan niet gewijzigd worden.", FileProblemTranslator.DomainV1.Translate(problem.Translate()).Message);
    }
}
