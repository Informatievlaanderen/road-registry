namespace RoadRegistry.BackOffice.Handlers.Sqs.Lambda.IntegrationTests.RunOnce;

using Be.Vlaanderen.Basisregisters.GrAr.Provenance;
using Editor.Schema;
using Editor.Schema.Extensions;
using FluentAssertions;
using FluentValidation;
using Framework;
using Messages;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IO;
using ChangeRoadNetworkValidator = RoadRegistry.BackOffice.Core.ChangeRoadNetworkValidator;
using RoadRegistry.BackOffice.Extensions;
using RoadRegistry.Extracts;
using RoadRegistry.Extracts.Schema;
using RoadRegistry.Extracts.Schemas.ExtractV1.RoadSegments;
using RoadRegistry.Hosts.Infrastructure.Extensions;
using Xunit.Abstractions;

/// <summary>
/// GAWR-7899. The V1 feature compare treated the integration road segments of an extract as identical road segments, so
/// every upload that still mentioned their road numbering or their grade separated junctions registered them again:
/// the same national, European or numbered road on the same road segment, and the same junction between the same two
/// road segments, each time under a new id. This removes those duplicates and keeps the oldest one (the lowest id).
///
/// WHICH RECORDS. Read from the editor projection (SQL Server), the source of the V1 extract:
/// - road numbering: the same road segment with the same number (and for a numbered road the same direction and
///   ordinal) more than once;
/// - grade separated junctions: the same upper and lower road segment more than once.
///
/// INWINNING. A road segment that takes part in an inwinning, completed or not, is left alone together with its road
/// numbering, and so is a junction of which the upper or the lower road segment does: once taken in they belong to
/// the V2 road network and a V1 change no longer applies to them. They come from the InwinningRoadSegments of the
/// extracts database and are listed as skipped.
///
/// HOW. As V1 changes on the road network command queue, the way DeleteRoadSegmentsRequestHandler does: one
/// ChangeRoadNetwork command with every removal, so the road network registers a single change; when one removal is
/// rejected, none is applied. The command host handles it; this does not wait for that. A removal goes by the id of
/// the link, so the link that is kept stays.
///
/// ENVIRONMENT. Everything comes from appsettings.runonce.{environment}.json next to the test assembly (git ignores
/// appsettings.*.json): ConnectionStrings:EditorProjections, ConnectionStrings:Extracts and
/// ConnectionStrings:Events.
///
/// This WRITES when <c>dryRun</c> is false: the commands land on the configured command queue. Deploy the fix of
/// GAWR-7899 first, otherwise the next upload brings the duplicates back. Run it on STG before PRD. Let the command
/// host and the editor projection catch up before running it again: a second run then finds nothing to remove.
/// </summary>
public class RemoveDuplicateRoadNumberingAndJunctions
{
    private const string Reason = "Dubbele wegnummering en ongelijkgrondse kruisingen verwijderen";

    private readonly ITestOutputHelper _outputHelper;

    public RemoveDuplicateRoadNumberingAndJunctions(ITestOutputHelper outputHelper)
    {
        _outputHelper = outputHelper;
    }

    [Fact]
    public async Task Run()
    {
        // tst, stg or prd: picks appsettings.runonce.{environment}.json.
        var environment = "stg";

        // Only lists what it would remove; set to false to write.
        var dryRun = true;

        var configuration = BuildConfiguration(environment);
        var sp = BuildServiceProvider(configuration);
        PrintTargets(environment, configuration, dryRun);

        await using var editorContext = sp.GetRequiredService<Func<EditorContext>>()();

        var links = await ReadDuplicateCandidates(editorContext);
        var plannedRemovals = PlanRemovals(links);

        var extractsContext = sp.GetRequiredService<ExtractsDbContext>();
        var inwinningRoadSegmentIds = (await extractsContext.GetInwinningRoadSegmentIds(
                plannedRemovals.SelectMany(RoadSegmentIdsOf).Distinct().Select(x => new RoadSegmentId(x)),
                CancellationToken.None))
            .Select(x => x.ToInt32())
            .ToHashSet();
        var (removals, inwinningRemovals) = ExcludeInwinning(plannedRemovals, inwinningRoadSegmentIds);

        var roadSegmentIds = removals
            .Where(x => x.Kind != Kind.GradeSeparatedJunction)
            .Select(x => x.RoadSegmentId)
            .Distinct()
            .ToList();
        var drawMethods = (await editorContext.RoadSegments
                .Where(x => roadSegmentIds.Contains(x.Id))
                .Select(x => new { x.Id, x.MethodId })
                .ToListAsync())
            .ToDictionary(x => x.Id, x => RoadSegmentGeometryDrawMethod.ByIdentifier[x.MethodId].ToString());

        foreach (var removal in removals)
        {
            _outputHelper.WriteLine($"  {removal.Kind} {removal.Describe()}: remove {removal.Id}, keep {removal.KeptId}");
        }

        foreach (var removal in inwinningRemovals)
        {
            _outputHelper.WriteLine($"  SKIPPED (inwinning) {removal.Kind} {removal.Describe()}: {removal.Id}");
        }

        _outputHelper.WriteLine(string.Empty);
        _outputHelper.WriteLine($"Records left alone because of an inwinning: {inwinningRemovals.Count}");
        _outputHelper.WriteLine($"Records to remove: {removals.Count}");
        foreach (var kind in Enum.GetValues<Kind>())
        {
            _outputHelper.WriteLine($"  {kind}: {removals.Count(x => x.Kind == kind)}");
        }

        var commands = BuildCommands(removals, drawMethods, out var skippedRoadSegmentIds);
        _outputHelper.WriteLine($"Commands: {commands.Count}");
        _outputHelper.WriteLine($"Road segments unknown to the editor projection, left alone: {skippedRoadSegmentIds.Count}{(skippedRoadSegmentIds.Count > 0 ? $" ({string.Join(", ", skippedRoadSegmentIds)})" : string.Empty)}");

        if (dryRun || commands.Count == 0)
        {
            return;
        }

        var commandQueue = sp.GetRequiredService<IRoadNetworkCommandQueue>();
        var validator = new ChangeRoadNetworkValidator();

        var queued = 0;
        foreach (var changeRoadNetwork in commands)
        {
            await validator.ValidateAndThrowAsync(changeRoadNetwork);

            await commandQueue.WriteAsync(
                new Command(changeRoadNetwork)
                    .WithProvenanceData(new RoadRegistryProvenanceData(Modification.Delete, reason: Reason)),
                CancellationToken.None);

            queued++;
            _outputHelper.WriteLine($"Queued {queued} of {commands.Count} ({changeRoadNetwork.RequestId})");
        }
    }

    [Fact]
    public void PlanRemovals_SameNumberOnSameRoadSegment_KeepsTheOldest()
    {
        var removals = PlanRemovals([
            NewLink(Kind.NationalRoad, 162063, 813907, "N494"),
            NewLink(Kind.NationalRoad, 137508, 813907, "N494"),
            NewLink(Kind.NationalRoad, 162073, 813907, "N494"),
            NewLink(Kind.NationalRoad, 162068, 813907, "N494")
        ]);

        removals.Select(x => x.Id).Should().Equal(162063, 162068, 162073);
        removals.Should().OnlyContain(x => x.KeptId == 137508);
    }

    [Fact]
    public void PlanRemovals_NumberWithLowerCaseLetter_KeepsTheNumberAsStored()
    {
        var removals = PlanRemovals([
            NewLink(Kind.NationalRoad, 81809, 778445, "N16a"),
            NewLink(Kind.NationalRoad, 161827, 778445, "N16a")
        ]);

        removals.Should().ContainSingle().Which.Number.Should().Be("N16a");
    }

    [Fact]
    public void PlanRemovals_DifferentNumberOrRoadSegmentOrKind_RemovesNothing()
    {
        var removals = PlanRemovals([
            NewLink(Kind.NationalRoad, 1, 10, "N43"),
            NewLink(Kind.NationalRoad, 2, 10, "N366"),
            NewLink(Kind.NationalRoad, 3, 11, "N43"),
            NewLink(Kind.EuropeanRoad, 4, 10, "E34"),
            NewLink(Kind.NumberedRoad, 5, 10, "N0430001"),
            NewLink(Kind.NumberedRoad, 6, 10, "N0430002")
        ]);

        removals.Should().BeEmpty();
    }

    [Fact]
    public void PlanRemovals_SameNumberedRoadWithOtherDirectionOrOrdinal_RemovesNothing()
    {
        var removals = PlanRemovals([
            NewLink(Kind.NumberedRoad, 1, 10, "N0430001") with { Discriminator = "1/100" },
            NewLink(Kind.NumberedRoad, 2, 10, "N0430001") with { Discriminator = "2/100" },
            NewLink(Kind.NumberedRoad, 3, 10, "N0430001") with { Discriminator = "1/200" }
        ]);

        removals.Should().BeEmpty();
    }

    [Fact]
    public void PlanRemovals_SameJunction_KeepsTheOldest()
    {
        var removals = PlanRemovals([
            new Link(Kind.GradeSeparatedJunction, 4752, 927808, "250369", string.Empty),
            new Link(Kind.GradeSeparatedJunction, 16567, 927808, "250369", string.Empty),
            new Link(Kind.GradeSeparatedJunction, 16568, 250369, "927808", string.Empty)
        ]);

        removals.Should().ContainSingle().Which.Should().BeEquivalentTo(
            new Removal(Kind.GradeSeparatedJunction, 16567, 4752, 927808, "250369"));
    }

    [Fact]
    public void ExcludeInwinning_LeavesInwinningRoadSegmentsAndTheirJunctionsAlone()
    {
        var national = new Removal(Kind.NationalRoad, 2, 1, 10, "N43");
        var nationalInwinning = new Removal(Kind.NationalRoad, 4, 3, 11, "N43");
        var junction = new Removal(Kind.GradeSeparatedJunction, 21, 20, 10, "12");
        var junctionUpperInwinning = new Removal(Kind.GradeSeparatedJunction, 23, 22, 11, "12");
        var junctionLowerInwinning = new Removal(Kind.GradeSeparatedJunction, 25, 24, 10, "11");

        var (removals, inwinningRemovals) = ExcludeInwinning(
            [national, nationalInwinning, junction, junctionUpperInwinning, junctionLowerInwinning],
            new HashSet<int> { 11 });

        removals.Should().Equal(national, junction);
        inwinningRemovals.Should().Equal(nationalInwinning, junctionUpperInwinning, junctionLowerInwinning);
    }

    [Fact]
    public void BuildCommands_OneCommandWithEveryRemoval()
    {
        var commands = BuildCommands(
            [
                new Removal(Kind.NationalRoad, 2, 1, 10, "N43"),
                new Removal(Kind.NumberedRoad, 4, 3, 10, "N0430001"),
                new Removal(Kind.EuropeanRoad, 6, 5, 11, "E34"),
                new Removal(Kind.NationalRoad, 8, 7, 12, "N1"),
                new Removal(Kind.GradeSeparatedJunction, 21, 20, 10, "11"),
                new Removal(Kind.GradeSeparatedJunction, 22, 20, 10, "11")
            ],
            new Dictionary<int, string>
            {
                [10] = RoadSegmentGeometryDrawMethod.Measured.ToString(),
                [11] = RoadSegmentGeometryDrawMethod.Measured.ToString()
            },
            out var skippedRoadSegmentIds);

        skippedRoadSegmentIds.Should().Equal(12);
        var changes = commands.Should().ContainSingle().Which.Changes;
        changes.Should().HaveCount(5);
        changes[0].RemoveRoadSegmentFromNationalRoad.Should().BeEquivalentTo(new RemoveRoadSegmentFromNationalRoad
        {
            AttributeId = 2,
            SegmentId = 10,
            Number = "N43",
            SegmentGeometryDrawMethod = RoadSegmentGeometryDrawMethod.Measured.ToString()
        });
        changes[1].RemoveRoadSegmentFromNumberedRoad.AttributeId.Should().Be(4);
        changes[2].RemoveRoadSegmentFromEuropeanRoad.AttributeId.Should().Be(6);
        changes.Skip(3).Select(x => x.RemoveGradeSeparatedJunction.Id).Should().Equal(21, 22);

        var validator = new ChangeRoadNetworkValidator();
        commands.Should().OnlyContain(x => validator.Validate(x).IsValid);
    }

    [Fact]
    public void BuildCommands_NothingToRemove_NoCommand()
    {
        var commands = BuildCommands([], new Dictionary<int, string>(), out _);

        commands.Should().BeEmpty();
    }

    // Only the links of a road segment that has more than one of that kind, and only the junctions whose pair of road
    // segments occurs more than once: the number of a link sits in its dbase record, so the rest is decided in memory.
    private static async Task<IReadOnlyList<Link>> ReadDuplicateCandidates(EditorContext context)
    {
        var manager = new RecyclableMemoryStreamManager();
        var encoding = WellKnownEncodings.WindowsAnsi;
        var links = new List<Link>();

        var nationalRoads = await context.RoadSegmentNationalRoadAttributes
            .Where(x => context.RoadSegmentNationalRoadAttributes.Count(y => y.RoadSegmentId == x.RoadSegmentId) > 1)
            .ToListAsync();
        links.AddRange(nationalRoads.Select(x =>
        {
            var record = new RoadSegmentNationalRoadAttributeDbaseRecord().FromBytes(x.DbaseRecord, manager, encoding);
            return new Link(Kind.NationalRoad, x.Id, x.RoadSegmentId, record.IDENT2.Value, string.Empty);
        }));

        var europeanRoads = await context.RoadSegmentEuropeanRoadAttributes
            .Where(x => context.RoadSegmentEuropeanRoadAttributes.Count(y => y.RoadSegmentId == x.RoadSegmentId) > 1)
            .ToListAsync();
        links.AddRange(europeanRoads.Select(x =>
        {
            var record = new RoadSegmentEuropeanRoadAttributeDbaseRecord().FromBytes(x.DbaseRecord, manager, encoding);
            return new Link(Kind.EuropeanRoad, x.Id, x.RoadSegmentId, record.EUNUMMER.Value, string.Empty);
        }));

        var numberedRoads = await context.RoadSegmentNumberedRoadAttributes
            .Where(x => context.RoadSegmentNumberedRoadAttributes.Count(y => y.RoadSegmentId == x.RoadSegmentId) > 1)
            .ToListAsync();
        links.AddRange(numberedRoads.Select(x =>
        {
            var record = new RoadSegmentNumberedRoadAttributeDbaseRecord().FromBytes(x.DbaseRecord, manager, encoding);
            return new Link(Kind.NumberedRoad, x.Id, x.RoadSegmentId, record.IDENT8.Value, $"{record.RICHTING.Value}/{record.VOLGNUMMER.Value}");
        }));

        var junctions = await context.GradeSeparatedJunctions
            .Where(x => context.GradeSeparatedJunctions.Count(y => y.UpperRoadSegmentId == x.UpperRoadSegmentId && y.LowerRoadSegmentId == x.LowerRoadSegmentId) > 1)
            .Select(x => new { x.Id, x.UpperRoadSegmentId, x.LowerRoadSegmentId })
            .ToListAsync();
        links.AddRange(junctions.Select(x => new Link(Kind.GradeSeparatedJunction, x.Id, x.UpperRoadSegmentId, x.LowerRoadSegmentId.ToString(), string.Empty)));

        return links;
    }

    // Of every group of the same link the oldest (the lowest id) is kept and the others are removed.
    private static IReadOnlyList<Removal> PlanRemovals(IReadOnlyCollection<Link> links)
    {
        return links
            // The number as it is stored: the road network compares it case sensitive (N16a), so it is sent as is.
            .GroupBy(x => (x.Kind, x.RoadSegmentId, Number: (x.Number ?? string.Empty).Trim(), x.Discriminator))
            .Where(x => x.Count() > 1)
            .SelectMany(group =>
            {
                var keptId = group.Min(x => x.Id);
                return group
                    .Where(x => x.Id != keptId)
                    .Select(x => new Removal(x.Kind, x.Id, keptId, x.RoadSegmentId, group.Key.Number));
            })
            .OrderBy(x => x.Kind)
            .ThenBy(x => x.RoadSegmentId)
            .ThenBy(x => x.Id)
            .ToList();
    }

    // The road segments a removal touches: the one of the road numbering, or both of a junction.
    private static IEnumerable<int> RoadSegmentIdsOf(Removal removal)
    {
        yield return removal.RoadSegmentId;

        if (removal.Kind == Kind.GradeSeparatedJunction)
        {
            yield return int.Parse(removal.Number);
        }
    }

    private static (IReadOnlyList<Removal> Removals, IReadOnlyList<Removal> InwinningRemovals) ExcludeInwinning(
        IReadOnlyCollection<Removal> removals,
        IReadOnlySet<int> inwinningRoadSegmentIds)
    {
        var inwinning = removals.ToLookup(x => RoadSegmentIdsOf(x).Any(inwinningRoadSegmentIds.Contains));
        return (inwinning[false].ToList(), inwinning[true].ToList());
    }

    // Every removal goes in one command, so the road network registers a single change. A road segment the editor
    // projection does not know has no geometry draw method to send along, so it is left alone.
    private static IReadOnlyList<ChangeRoadNetwork> BuildCommands(
        IReadOnlyCollection<Removal> removals,
        IReadOnlyDictionary<int, string> drawMethods,
        out IReadOnlyList<int> skippedRoadSegmentIds)
    {
        var changes = new List<RequestedChange>();
        var skipped = new List<int>();

        foreach (var roadSegment in removals.Where(x => x.Kind != Kind.GradeSeparatedJunction).GroupBy(x => x.RoadSegmentId).OrderBy(x => x.Key))
        {
            if (!drawMethods.TryGetValue(roadSegment.Key, out var drawMethod))
            {
                skipped.Add(roadSegment.Key);
                continue;
            }

            changes.AddRange(roadSegment.Select(x => x.Kind switch
            {
                Kind.NationalRoad => new RequestedChange
                {
                    RemoveRoadSegmentFromNationalRoad = new RemoveRoadSegmentFromNationalRoad
                    {
                        AttributeId = x.Id, SegmentId = x.RoadSegmentId, Number = x.Number, SegmentGeometryDrawMethod = drawMethod
                    }
                },
                Kind.EuropeanRoad => new RequestedChange
                {
                    RemoveRoadSegmentFromEuropeanRoad = new RemoveRoadSegmentFromEuropeanRoad
                    {
                        AttributeId = x.Id, SegmentId = x.RoadSegmentId, Number = x.Number, SegmentGeometryDrawMethod = drawMethod
                    }
                },
                Kind.NumberedRoad => new RequestedChange
                {
                    RemoveRoadSegmentFromNumberedRoad = new RemoveRoadSegmentFromNumberedRoad
                    {
                        AttributeId = x.Id, SegmentId = x.RoadSegmentId, Number = x.Number, SegmentGeometryDrawMethod = drawMethod
                    }
                },
                _ => throw new InvalidOperationException($"Unexpected kind {x.Kind}")
            }));
        }

        changes.AddRange(removals
            .Where(x => x.Kind == Kind.GradeSeparatedJunction)
            .OrderBy(x => x.Id)
            .Select(x => new RequestedChange
            {
                RemoveGradeSeparatedJunction = new RemoveGradeSeparatedJunction { Id = x.Id }
            }));

        skippedRoadSegmentIds = skipped;
        return changes.Count > 0
            ? [BuildCommand(changes)]
            : [];
    }

    private static ChangeRoadNetwork BuildCommand(IEnumerable<RequestedChange> changes)
    {
        return new ChangeRoadNetwork
        {
            RequestId = ChangeRequestId.FromUploadId(new UploadId(Guid.NewGuid())),
            Changes = changes.ToArray(),
            Reason = Reason,
            OrganizationId = OrganizationId.DigitaalVlaanderen,
            Operator = OrganizationId.DigitaalVlaanderen
        };
    }

    private static Link NewLink(Kind kind, int id, int roadSegmentId, string number)
    {
        return new Link(kind, id, roadSegmentId, number, string.Empty);
    }

    private void PrintTargets(string environment, IConfiguration configuration, bool dryRun)
    {
        _outputHelper.WriteLine($"Environment: {environment}{(dryRun ? " (dry run)" : string.Empty)}");
        _outputHelper.WriteLine($"  Editor projection: {DescribeSqlServer(configuration.GetConnectionString(WellKnownConnectionNames.EditorProjections))}");
        _outputHelper.WriteLine($"  Extracts (inwinning): {DescribeSqlServer(configuration.GetConnectionString(WellKnownConnectionNames.Extracts))}");
        _outputHelper.WriteLine($"  Events (command queue): {DescribeSqlServer(configuration.GetConnectionString(WellKnownConnectionNames.Events))}");
        _outputHelper.WriteLine(string.Empty);
    }

    private static string DescribeSqlServer(string? connectionString)
    {
        if (string.IsNullOrEmpty(connectionString))
        {
            return "(not configured)";
        }

        var builder = new SqlConnectionStringBuilder(connectionString);
        return $"{builder.DataSource}/{builder.InitialCatalog}";
    }

    private static IConfiguration BuildConfiguration(string environment)
    {
        return new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile($"appsettings.runonce.{environment}.json", optional: false, reloadOnChange: false)
            .Build();
    }

    private static IServiceProvider BuildServiceProvider(IConfiguration configuration)
    {
        // The dbase records are read in Windows-1252.
        System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);

        var services = new ServiceCollection()
            .AddSingleton(configuration)
            .AddLogging();

        services
            .AddEditorContext()
            .AddExtractsDbContext(QueryTrackingBehavior.NoTracking)
            .AddStreamStore()
            .AddSingleton(new ApplicationMetadata(RoadRegistryApplication.BackOffice))
            .AddRoadNetworkCommandQueue();

        return services.BuildServiceProvider().CreateScope().ServiceProvider;
    }

    private enum Kind
    {
        NationalRoad,
        EuropeanRoad,
        NumberedRoad,
        GradeSeparatedJunction
    }

    // For a junction RoadSegmentId is the upper road segment and Number the lower one. Discriminator tells apart the
    // links that share a number but are no duplicates: the direction and ordinal of a numbered road.
    private sealed record Link(Kind Kind, int Id, int RoadSegmentId, string Number, string Discriminator);

    private sealed record Removal(Kind Kind, int Id, int KeptId, int RoadSegmentId, string Number)
    {
        public string Describe()
        {
            return Kind == Kind.GradeSeparatedJunction
                ? $"upper {RoadSegmentId} / lower {Number}"
                : $"{RoadSegmentId} / {Number}";
        }
    }
}
