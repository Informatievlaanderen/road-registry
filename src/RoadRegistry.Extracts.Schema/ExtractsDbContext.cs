namespace RoadRegistry.Extracts.Schema;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BackOffice;
using BackOffice.Abstractions.Exceptions;
using Be.Vlaanderen.Basisregisters.GrAr.CrsTransform;
using Be.Vlaanderen.Basisregisters.ProjectionHandling.Runner;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetTopologySuite.Geometries;

public class ExtractsDbContext : RunnerDbContext<ExtractsDbContext>
{
    public ExtractsDbContext()
    {
    }

    // This needs to be DbContextOptions<T> for Autofac!
    public ExtractsDbContext(DbContextOptions<ExtractsDbContext> options)
        : base(options)
    {
    }

    public override string ProjectionStateSchema => WellKnownSchemas.ExtractsSchema;

    public DbSet<ExtractRequest> ExtractRequests { get; set; }
    public DbSet<ExtractDownload> ExtractDownloads { get; set; }
    public DbSet<ExtractUpload> ExtractUploads { get; set; }
    public DbSet<ExtractUploadStatusHistory> ExtractUploadStatusHistory { get; set; }
    public DbSet<Inwinningszone> Inwinningszones { get; set; }
    public DbSet<InwinningRoadSegment> InwinningRoadSegments { get; set; }
    public DbSet<DataValidationQueueItem> DataValidationQueue { get; set; }

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        base.OnConfiguring(optionsBuilder);

        if (!optionsBuilder.IsConfigured)
        {
            optionsBuilder.UseRoadRegistryInMemorySqlServer();
        }
    }

    internal static void ConfigureSqlServerOptions(SqlServerDbContextOptionsBuilder sqlServerOptions)
    {
        sqlServerOptions.UseNetTopologySuite();
    }

    // The intersection is worked out here rather than by the database, because the stored contours are not all in the
    // same coordinate system: everything written from now on is Lambert 2008, but rows predating that are Lambert 72,
    // and SQL Server cannot reproject. Intersecting two geometries with different SRIDs finds nothing, so both sides
    // are brought to Lambert 2008 first. There are only ever a handful of open extracts, so loading them is cheap.
    public async Task<List<Guid>> GetOverlappingExtractDownloadIds(Geometry geometry, CancellationToken cancellationToken)
    {
        geometry = (Geometry)GeometryTranslator.Translate(GeometryTranslator.TranslateToRoadNetworkExtractGeometry((IPolygonal)geometry, -0.001));
        var contour = ToLambert08(geometry);

        var openExtractDownloads = await ExtractDownloads
            .AsNoTracking()
            .Where(x => !x.IsInformative && !x.Closed)
            .Select(x => new { x.DownloadId, x.Contour })
            .ToListAsync(cancellationToken);

        return openExtractDownloads
            .Select(x => new { x.DownloadId, Intersection = ToLambert08(x.Contour).Intersection(contour) })
            .Where(x => (x.Intersection is Polygon polygon && polygon.Area > 0)
                        || (x.Intersection is MultiPolygon multiPolygon && multiPolygon.Area > 0))
            .Select(x => x.DownloadId)
            .Distinct()
            .ToList();
    }

    public async Task<bool> HasInwinningRoadSegments(IEnumerable<RoadSegmentId> roadSegmentIds, CancellationToken cancellationToken)
    {
        const int batchSize = 2000; // SQL Server handles ~2100 params well
        var segmentIdsList = roadSegmentIds.Distinct().ToList();

        for (var i = 0; i < segmentIdsList.Count; i += batchSize)
        {
            var batch = segmentIdsList.Skip(i).Take(batchSize).Select(x => x.ToInt32());
            var hasInwinning = await InwinningRoadSegments
                .AnyAsync(x => batch.Contains(x.RoadSegmentId), cancellationToken: cancellationToken);
            if (hasInwinning)
            {
                return true;
            }
        }

        return false;
    }

    public async Task<IReadOnlyCollection<RoadSegmentId>> GetInwinningRoadSegmentIds(IEnumerable<RoadSegmentId> roadSegmentIds, CancellationToken cancellationToken)
    {
        const int batchSize = 2000; // SQL Server handles ~2100 params well
        var segmentIdsList = roadSegmentIds.Distinct().ToList();

        var inwinningRoadSegmentIds = new List<RoadSegmentId>();

        for (var i = 0; i < segmentIdsList.Count; i += batchSize)
        {
            var batch = segmentIdsList.Skip(i).Take(batchSize).Select(x => x.ToInt32());
            var inwinningIds = await InwinningRoadSegments
                .Where(x => batch.Contains(x.RoadSegmentId))
                .Select(x => x.RoadSegmentId)
                .ToListAsync(cancellationToken);
            inwinningRoadSegmentIds.AddRange(inwinningIds.Select(x => new RoadSegmentId(x)));
        }

        return inwinningRoadSegmentIds;
    }

    // Records a road segment as an inwinning of its own that is already done, unless it takes part in one already.
    // A sketched segment belongs to no municipality's inwinning, so without this it would read as 'nietGestart'.
    //
    // Lives here rather than in the caller because the callers import Marten, whose AnyAsync would be picked over
    // Entity Framework's and then fail to cast the queryable.
    public async Task EnsureCompletedInwinningRoadSegment(RoadSegmentId roadSegmentId, CancellationToken cancellationToken)
    {
        var isPartOfAnInwinning = await InwinningRoadSegments
            .AnyAsync(x => x.RoadSegmentId == roadSegmentId.ToInt32(), cancellationToken);
        if (isPartOfAnInwinning)
        {
            return;
        }

        InwinningRoadSegments.Add(new InwinningRoadSegment
        {
            NisCode = null,
            RoadSegmentId = roadSegmentId.ToInt32(),
            Completed = true
        });
        await SaveChangesAsync(cancellationToken);
    }

    // The inwinningsstatus of each of the given road segments: 'compleet' once every inwinning a segment takes part in
    // is done, 'locked' while any of them is still running - so every requested identifier comes back, whether or not
    // it is being collected.
    //
    // A segment that takes part in no inwinning is 'nietGestart', unless it is a V2 road segment. Those only exist
    // because an inwinning was completed or because a V2 edit created them - the parts of a split, the result of a
    // merge, a sketched segment - and an edit is only allowed on segments whose inwinning is done. Such a segment is
    // 'compleet' without ever being recorded here. The V2 road segments live in the event store rather than in this
    // database, so the caller says which ones they are; it is only asked about segments that have no record here.
    //
    // Not knowing an identifier here is not the same as it not existing: a caller that has to tell those apart has to
    // look the road segment up itself.
    public async Task<IReadOnlyDictionary<RoadSegmentId, Inwinningsstatus>> GetInwinningsstatus(
        IEnumerable<RoadSegmentId> roadSegmentIds,
        Func<IReadOnlyCollection<RoadSegmentId>, CancellationToken, Task<IReadOnlyCollection<RoadSegmentId>>> selectV2RoadSegmentIds,
        CancellationToken cancellationToken)
    {
        const int batchSize = 2000; // SQL Server handles ~2100 params well
        var segmentIdsList = roadSegmentIds.Distinct().ToList();

        var completedByRoadSegmentId = new Dictionary<int, bool>();

        for (var i = 0; i < segmentIdsList.Count; i += batchSize)
        {
            var batch = segmentIdsList.Skip(i).Take(batchSize).Select(x => x.ToInt32());
            var inwinningRoadSegments = await InwinningRoadSegments
                .AsNoTracking()
                .Where(x => batch.Contains(x.RoadSegmentId))
                .Select(x => new { x.RoadSegmentId, x.Completed })
                .ToListAsync(cancellationToken);

            foreach (var inwinningRoadSegment in inwinningRoadSegments)
            {
                completedByRoadSegmentId[inwinningRoadSegment.RoadSegmentId] =
                    completedByRoadSegmentId.TryGetValue(inwinningRoadSegment.RoadSegmentId, out var completed)
                        ? completed && inwinningRoadSegment.Completed
                        : inwinningRoadSegment.Completed;
            }
        }

        var notRecordedRoadSegmentIds = segmentIdsList
            .Where(x => !completedByRoadSegmentId.ContainsKey(x.ToInt32()))
            .ToList();
        var v2RoadSegmentIds = notRecordedRoadSegmentIds.Count > 0
            ? (await selectV2RoadSegmentIds(notRecordedRoadSegmentIds, cancellationToken)).ToHashSet()
            : [];

        return segmentIdsList.ToDictionary(
            roadSegmentId => roadSegmentId,
            roadSegmentId => completedByRoadSegmentId.TryGetValue(roadSegmentId.ToInt32(), out var completed)
                ? completed ? Inwinningsstatus.Compleet : Inwinningsstatus.Locked
                : v2RoadSegmentIds.Contains(roadSegmentId) ? Inwinningsstatus.Compleet : Inwinningsstatus.NietGestart);
    }

    // Every road segment that took part in at least one completed inwinning. Once ingewonnen it stays that way: a later
    // inwinning that locks it again does not undo it, so unlike GetInwinningsstatus this does not ask whether every
    // inwinning it takes part in is done.
    public async Task<IReadOnlyCollection<RoadSegmentId>> GetAtLeastOnceCompletedInwinningRoadSegmentIds(CancellationToken cancellationToken)
    {
        var roadSegmentIds = await InwinningRoadSegments
            .AsNoTracking()
            .Where(x => x.Completed)
            .Select(x => x.RoadSegmentId)
            .Distinct()
            .ToListAsync(cancellationToken);

        return roadSegmentIds.Select(x => new RoadSegmentId(x)).ToList();
    }

    public async Task<IReadOnlyCollection<RoadSegmentId>> CheckWhichOverlapWithInwinningszone(IEnumerable<(MultiLineString Geometry, RoadSegmentId TemporaryId)> roadSegments, CancellationToken cancellationToken)
    {
        var inwinningszonesGeometries = await Inwinningszones
            .AsNoTracking()
            .Select(x => x.Contour)
            .ToListAsync(cancellationToken);

        var preparedZones = inwinningszonesGeometries
            .Select(x => NetTopologySuite.Geometries.Prepared.PreparedGeometryFactory.Prepare(ToLambert08(x)))
            .ToList();

        var lb08RoadSegments = roadSegments.Select(x => x with { Geometry = ToLambert08(x.Geometry)}).ToArray();

        var overlappingIds = lb08RoadSegments
            .AsParallel()
            .Where(segment => preparedZones.Any(zone => zone.Intersects(segment.Geometry)))
            .Select(x => x.TemporaryId)
            .ToList();

        return overlappingIds;
    }

    public async Task<bool> IsCompletelyWithinCompletedInwinningszone(MultiLineString geometry, CancellationToken cancellationToken)
    {
        var zones = await Inwinningszones
            .AsNoTracking()
            .Where(x => x.Completed)
            .Select(x => x.Contour)
            .ToListAsync(cancellationToken);

        if (zones.Count == 0)
            return false;

        var union = NetTopologySuite.Operation.Union.UnaryUnionOp.Union(zones.Select(ToLambert08));

        return NetTopologySuite.Geometries.Prepared.PreparedGeometryFactory
            .Prepare(union)
            .Covers(ToLambert08(geometry));
    }

    // Only Lambert 72 needs converting. Anything else is left as it is rather than rejected: this is a query, and a
    // geometry whose reference system we cannot place is answered by the comparison itself, not by an exception.
    private static T ToLambert08<T>(T geometry)
        where T : Geometry
    {
        return geometry.SRID == WellknownSrids.Lambert72
            ? geometry.TransformFromLambert72To08()
            : geometry;
    }

    public async Task<bool> IsUploadAcceptedAsync(UploadId uploadId, CancellationToken cancellationToken)
    {
        var status = await ExtractUploads
            .AsNoTracking()
            .Where(x => x.UploadId == uploadId.ToGuid())
            .Select(x => x.Status)
            .SingleOrDefaultAsync(cancellationToken);
        return status == ExtractUploadStatus.Accepted;
    }

    // An upload we cannot find has no status, so it does not have this one either: Any says that, where reading the
    // status and comparing it would read a missing record as Processing, the status that happens to be the default.
    public async Task<bool> HasUploadStatusAsync(UploadId uploadId, ExtractUploadStatus status, CancellationToken cancellationToken)
    {
        return await ExtractUploads
            .AsNoTracking()
            .AnyAsync(x => x.UploadId == uploadId.ToGuid() && x.Status == status, cancellationToken);
    }

    public async Task UploadAcceptedAsync(UploadId uploadId, CancellationToken cancellationToken)
    {
        await UpdateExtractUpload(uploadId, async record =>
        {
            record.Status = ExtractUploadStatus.Accepted;

            var extractDownload = await ExtractDownloads.SingleAsync(x => x.DownloadId == record.DownloadId, cancellationToken);
            extractDownload.Close();
        }, cancellationToken);
    }

    public async Task AutomaticValidationFailedAsync(UploadId uploadId, CancellationToken cancellationToken)
    {
        await UpdateExtractUpload(uploadId, record =>
        {
            record.Status = ExtractUploadStatus.AutomaticValidationFailed;
            return Task.CompletedTask;
        }, cancellationToken);
    }
    public async Task AutomaticValidationFailedAsync(UploadId uploadId, string qualityReportUrl, CancellationToken cancellationToken)
    {
        await UpdateExtractUpload(uploadId, record =>
        {
            record.Status = ExtractUploadStatus.AutomaticValidationFailed;
            record.QualityReportUrl = qualityReportUrl;
            return Task.CompletedTask;
        }, cancellationToken);
    }

    public async Task AutomaticValidationSucceededAsync(UploadId uploadId, CancellationToken cancellationToken)
    {
        await UpdateExtractUpload(uploadId, record =>
        {
            record.Status = ExtractUploadStatus.AutomaticValidationSucceeded;
            return Task.CompletedTask;
        }, cancellationToken);
    }

    public async Task ManualValidationFailedAsync(UploadId uploadId, string qualityReportUrl, CancellationToken cancellationToken)
    {
        await UpdateExtractUpload(uploadId, record =>
        {
            record.Status = ExtractUploadStatus.ManualValidationFailed;
            record.QualityReportUrl = qualityReportUrl;
            return Task.CompletedTask;
        }, cancellationToken);
    }

    public async Task ExtractApprovedAsync(DownloadId downloadId, CancellationToken cancellationToken)
    {
        var extractDownload = await ExtractDownloads.SingleAsync(x => x.DownloadId == downloadId.ToGuid(), cancellationToken);
        extractDownload.Approved = true;

        await SaveChangesAsync(cancellationToken);
    }

    public async Task ProcessingFailedAsync(UploadId uploadId, CancellationToken cancellationToken)
    {
        await UpdateExtractUpload(uploadId, record =>
        {
            record.Status = ExtractUploadStatus.ProcessingFailed;
            return Task.CompletedTask;
        }, cancellationToken);
    }

    public async Task SetQualityReportUrlAsync(UploadId uploadId, string qualityReportUrl, CancellationToken cancellationToken)
    {
        await UpdateExtractUpload(uploadId, record =>
        {
            record.QualityReportUrl = qualityReportUrl;
            return Task.CompletedTask;
        }, cancellationToken);
    }

    private async Task UpdateExtractUpload(UploadId uploadId, Func<ExtractUpload, Task> change, CancellationToken cancellationToken)
    {
        var record = await ExtractUploads.SingleOrDefaultAsync(x => x.UploadId == uploadId.ToGuid(), cancellationToken);
        if (record is null)
        {
            throw new UploadExtractNotFoundException($"Could find extractupload with uploadId {uploadId}");
        }

        var currentStatus = record.Status;
        await change(record);
        if (currentStatus != record.Status)
        {
            ExtractUploadStatusHistory.Add(new ExtractUploadStatusHistory
            {
                UploadId = uploadId,
                Status = record.Status,
                Timestamp = DateTimeOffset.UtcNow
            });
        }

        await SaveChangesAsync(cancellationToken);
    }
}

public static class ExtractsDbContextExtensions
{
    public static IServiceCollection AddExtractsDbContext(this IServiceCollection services, QueryTrackingBehavior queryTrackingBehavior)
    {
        return services
            .AddDbContext<ExtractsDbContext>((sp, options) => options
                .UseLoggerFactory(sp.GetRequiredService<ILoggerFactory>())
                .UseQueryTrackingBehavior(queryTrackingBehavior)
                .UseSqlServer(
                    sp.GetRequiredService<IConfiguration>().GetRequiredConnectionString(WellKnownConnectionNames.Extracts, WellKnownConnectionNames.RoadRegistry),
                    ExtractsDbContext.ConfigureSqlServerOptions));
    }

    public static IServiceCollection AddExtractsDbContextFactory(this IServiceCollection services, QueryTrackingBehavior queryTrackingBehavior, string connectionStringName)
    {
        return services
            .AddDbContextFactory<ExtractsDbContext>((sp, options) => options
                .UseLoggerFactory(sp.GetRequiredService<ILoggerFactory>())
                .UseQueryTrackingBehavior(queryTrackingBehavior)
                .UseSqlServer(
                    sp.GetRequiredService<IConfiguration>().GetRequiredConnectionString(connectionStringName, WellKnownConnectionNames.RoadRegistry),
                    ExtractsDbContext.ConfigureSqlServerOptions));
    }
}
