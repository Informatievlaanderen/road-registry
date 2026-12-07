namespace RoadRegistry.BackOffice.ZipArchiveWriters.Tests.BackOffice.FeatureCompare
{
    using System.Diagnostics;
    using System.IO.Compression;
    using System.Text;
    using FluentAssertions;
    using MartinCostello.Logging.XUnit;
    using Microsoft.Extensions.Logging;
    using NetTopologySuite.Geometries;
    using NetTopologySuite.IO;
    using RoadRegistry.BackOffice.FeatureCompare;
    using RoadRegistry.BackOffice.Uploads;
    using RoadRegistry.BackOffice.ZipArchiveWriters.Tests.BackOffice.FeatureCompare.Inwinning;
    using RoadRegistry.Extensions;
    using RoadRegistry.Extracts;
    using RoadRegistry.Extracts.FeatureCompare.Inwinning.RoadSegment;
    using RoadRegistry.Extracts.Uploads;
    using Xunit.Abstractions;

    public class ZipArchiveFeatureCompareTranslatorTests
    {
        private readonly ITestOutputHelper _outputHelper;

        public ZipArchiveFeatureCompareTranslatorTests(ITestOutputHelper outputHelper)
        {
            _outputHelper = outputHelper;
        }

        //[Fact]
        [Fact(Skip = "For debugging purposes, run feature compare v3 on a local archive")]
        public async Task RunFeatureCompareV3()
        {
            var path = @"1acecb107bcc44be91ded9cb7291b9ee.zip";

            var loggerFactory = new LoggerFactory([new XUnitLoggerProvider(_outputHelper, new XUnitLoggerOptions())]);

            var translator = ZipArchiveFeatureCompareTranslatorV3Builder.Create(loggerFactory: loggerFactory,
                grbOgcApiFeaturesDownloader: new GrbOgcApiFeaturesDownloader(new HttpClient(), "https://geo.api.vlaanderen.be/GRB/ogc/features/v1"));

            var sw = Stopwatch.StartNew();
            try
            {
                using (var fileStream = File.OpenRead(path))
                {
                    var archive = new ZipArchive(fileStream);

                    var translatedChanges = await translator.TranslateAsync(archive, ZipArchiveMetadata.Empty, CancellationToken.None);
                }
            }
            catch (ZipArchiveValidationException ex)
            {
                foreach (var problem in ex.Problems)
                {
                    _outputHelper.WriteLine(problem.Describe());
                }

                throw;
            }

            _outputHelper.WriteLine($"Duration: {sw.Elapsed}");
        }

        //[Fact]
        [Fact(Skip = "For debugging purposes, run feature compare v2 on a local archive")]
        public async Task RunFeatureCompareV2()
        {
            var path = @"C:\Users\RikDePeuter\Downloads\be5bf26d75e4414fb32243f0565a9cdb.zip";

            var loggerFactory = new LoggerFactory([new XUnitLoggerProvider(_outputHelper, new XUnitLoggerOptions())]);
            var validator = ZipArchiveBeforeFeatureCompareValidatorV2Builder.Create();
            var translator = ZipArchiveFeatureCompareTranslatorV2Builder.Create(loggerFactory: loggerFactory);
            /*
            var translator = ZipArchiveFeatureCompareTranslator.Create([
                new RoadNodeFeatureCompareTranslator(new RoadNodeFeatureCompareFeatureReader(FileEncoding.UTF8)),
                new RoadSegmentFeatureCompareTranslator(new RoadSegmentFeatureCompareFeatureReader(FileEncoding.UTF8), new FakeOrganizationCache(), new FakeStreetNameCache()),
                new GradeSeparatedJunctionFeatureCompareTranslator(new GradeSeparatedJunctionFeatureCompareFeatureReader(FileEncoding.UTF8)),
            ], new NullLogger<ZipArchiveFeatureCompareTranslator>());
            */

            var sw = Stopwatch.StartNew();
            try
            {
                using (var fileStream = File.OpenRead(path))
                {
                    var archive = new ZipArchive(fileStream);
                    await validator.ValidateAsync(archive, ZipArchiveMetadata.Empty, CancellationToken.None);
                    //var sw4 = Stopwatch.StartNew();
                    //for (var i = 0; i < 10; i++)
                    //{
                    //    var sw3 = Stopwatch.StartNew();
                    //    await validator.ValidateAsync(archive, ZipArchiveMetadata.Empty, CancellationToken.None);
                    //    _outputHelper.WriteLine($"Duration validator run {i}: {sw3.Elapsed}");
                    //}
                    //var elapsed4 = sw4.Elapsed;
                    //_outputHelper.WriteLine($"Total duration validator 10 runs: {sw4.Elapsed}");

                    await translator.TranslateAsync(archive, CancellationToken.None);
                    // var sw2 = Stopwatch.StartNew();
                    // for (var i = 0; i < 10; i++)
                    // {
                    //     var sw3 = Stopwatch.StartNew();
                    //     var changes = await translator.TranslateAsync(archive, CancellationToken.None);
                    //     _outputHelper.WriteLine($"Duration translator run {i}: {sw3.Elapsed}");
                    // }

                    //var elapsed = sw2.Elapsed;
                    //_outputHelper.WriteLine($"Total duration translator 10 runs: {sw2.Elapsed}");
                }
            }
            catch (ZipArchiveValidationException ex)
            {
                foreach (var problem in ex.Problems)
                {
                    _outputHelper.WriteLine(problem.Describe());
                }

                throw;
            }

            _outputHelper.WriteLine($"Duration: {sw.Elapsed}");
        }
    }
}
