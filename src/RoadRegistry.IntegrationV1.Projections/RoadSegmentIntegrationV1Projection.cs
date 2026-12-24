namespace RoadRegistry.IntegrationV1.Projections;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Be.Vlaanderen.Basisregisters.GrAr.Provenance;
using JasperFx.Events;
using Microsoft.EntityFrameworkCore;
using NodaTime;
using RoadRegistry.Extensions;
using RoadRegistry.Infrastructure.MartenDb.Projections;
using RoadRegistry.RoadSegment.Events.V1;
using RoadRegistry.RoadSegment.Events.V1.ValueObjects;
using RoadRegistry.RoadSegment.Events.V2;
using RoadRegistry.ValueObjects;
using Schema;
using Schema.Records;

public class RoadSegmentIntegrationV1Projection : RunnerDbContextRoadNetworkChangesProjection<IntegrationV1Context>,
    IBatchPrefetchingRoadNetworkChangesProjection<IntegrationV1Context>
{
    // Which road segments this batch loaded, and into which context. Weak, because this projection outlives the context.
    private readonly WeakReference<IntegrationV1Context> _prefetchedContext = new(null!);
    private HashSet<int> _prefetchedIds = [];

    public RoadSegmentIntegrationV1Projection()
    {
        // An import has a history of its own from before the road registry: every part of it says who made it and when.
        When<IEvent<ImportedRoadSegment>>((context, e, ct) =>
            Add(context, e, e.Data.RoadSegmentId, segment =>
            {
                SetAttributes(segment, e.Data.Status, e.Data.Morphology, e.Data.Category, e.Data.AccessRestriction, e.Data.MaintenanceAuthority);
                SetMethod(segment, e.Data.GeometryDrawMethod);
                SetGeometry(segment, e.Data.Geometry, e.Data.GeometryVersion);
                segment.StartNodeId = e.Data.StartNodeId;
                segment.EndNodeId = e.Data.EndNodeId;
                segment.LeftSideStreetNameId = e.Data.LeftSide.StreetNameId;
                segment.RightSideStreetNameId = e.Data.RightSide.StreetNameId;
                segment.Version = e.Data.Version;
                segment.SetCreatedOn(ToInstant(e.Data.RecordingDate));
                segment.SetVersion(ToInstant(e.Data.Origin.Since), e.Data.Origin.OrganizationId);

                foreach (var lane in e.Data.Lanes)
                {
                    Write(segment.Lanes, lane.AttributeId, Origin.Of(lane.Origin), x => SetLane(x, lane.AsOfGeometryVersion, lane.FromPosition, lane.ToPosition, lane.Count, lane.Direction));
                }
                foreach (var surface in e.Data.Surfaces)
                {
                    Write(segment.Surfaces, surface.AttributeId, Origin.Of(surface.Origin), x => SetSurface(x, surface.AsOfGeometryVersion, surface.FromPosition, surface.ToPosition, surface.Type));
                }
                foreach (var width in e.Data.Widths)
                {
                    Write(segment.Widths, width.AttributeId, Origin.Of(width.Origin), x => SetWidth(x, width.AsOfGeometryVersion, width.FromPosition, width.ToPosition, width.Width));
                }
                foreach (var road in e.Data.PartOfEuropeanRoads)
                {
                    Write(segment.EuropeanRoads, road.AttributeId, Origin.Of(road.Origin), x => x.Number = road.Number);
                }
                foreach (var road in e.Data.PartOfNationalRoads)
                {
                    Write(segment.NationalRoads, road.AttributeId, Origin.Of(road.Origin), x => x.Number = road.Number);
                }
                foreach (var road in e.Data.PartOfNumberedRoads)
                {
                    Write(segment.NumberedRoads, road.AttributeId, Origin.Of(road.Origin), x => SetNumberedRoad(x, road.Number, road.Direction, road.Ordinal));
                }
            }, ct));

        When<IEvent<RoadSegmentAdded>>((context, e, ct) =>
            Add(context, e, e.Data.RoadSegmentId, segment =>
            {
                SetAttributes(segment, e.Data.Status, e.Data.Morphology, e.Data.Category, e.Data.AccessRestriction, e.Data.MaintenanceAuthority);
                SetMethod(segment, e.Data.GeometryDrawMethod);
                SetGeometry(segment, e.Data.Geometry, e.Data.GeometryVersion);
                segment.StartNodeId = e.Data.StartNodeId;
                segment.EndNodeId = e.Data.EndNodeId;
                segment.LeftSideStreetNameId = e.Data.LeftSide.StreetNameId;
                segment.RightSideStreetNameId = e.Data.RightSide.StreetNameId;
                SetDynamicAttributes(segment, e.Data.Lanes, e.Data.Surfaces, e.Data.Widths, e.Data.Provenance);
                segment.Version = e.Data.Version;
                segment.SetCreatedOn(e.Data.Provenance);
                segment.SetVersion(e.Data.Provenance);
            }, ct));

        // Carries the whole road segment, so it can also start one. The road numbers have events of their own.
        When<IEvent<RoadSegmentModified>>((context, e, ct) =>
            AddOrModify(context, e, e.Data.RoadSegmentId, e.Data.Version, e.Data.Provenance, segment =>
            {
                SetAttributes(segment, e.Data.Status, e.Data.Morphology, e.Data.Category, e.Data.AccessRestriction, e.Data.MaintenanceAuthority);
                SetMethod(segment, e.Data.GeometryDrawMethod);
                SetGeometry(segment, e.Data.Geometry, e.Data.GeometryVersion);
                segment.StartNodeId = e.Data.StartNodeId;
                segment.EndNodeId = e.Data.EndNodeId;
                segment.LeftSideStreetNameId = e.Data.LeftSide.StreetNameId;
                segment.RightSideStreetNameId = e.Data.RightSide.StreetNameId;
                SetDynamicAttributes(segment, e.Data.Lanes, e.Data.Surfaces, e.Data.Widths, e.Data.Provenance);
            }, ct));

        // Carries only what changed. A side that is carried without a street name lost the one it had.
        When<IEvent<RoadSegmentAttributesModified>>((context, e, ct) =>
            Modify(context, e, e.Data.RoadSegmentId, e.Data.Version, e.Data.Provenance, segment =>
            {
                SetAttributes(segment, e.Data.Status, e.Data.Morphology, e.Data.Category, e.Data.AccessRestriction, e.Data.MaintenanceAuthority);
                if (e.Data.LeftSide is not null)
                {
                    segment.LeftSideStreetNameId = e.Data.LeftSide.StreetNameId;
                }
                if (e.Data.RightSide is not null)
                {
                    segment.RightSideStreetNameId = e.Data.RightSide.StreetNameId;
                }
                SetDynamicAttributes(segment, e.Data.Lanes, e.Data.Surfaces, e.Data.Widths, e.Data.Provenance);
            }, ct));

        When<IEvent<RoadSegmentGeometryModified>>((context, e, ct) =>
            Modify(context, e, e.Data.RoadSegmentId, e.Data.Version, e.Data.Provenance, segment =>
            {
                SetGeometry(segment, e.Data.Geometry, e.Data.GeometryVersion);
                SetDynamicAttributes(segment, e.Data.Lanes, e.Data.Surfaces, e.Data.Widths, e.Data.Provenance);
            }, ct));

        // Null is a side that does not change. Comes from the street name registry rather than from an organization, so
        // the one that made the last change stays.
        When<IEvent<RoadSegmentStreetNamesChanged>>((context, e, ct) =>
            Update(context, e, e.Data.RoadSegmentId, segment =>
            {
                segment.LeftSideStreetNameId = e.Data.LeftSideStreetNameId ?? segment.LeftSideStreetNameId;
                segment.RightSideStreetNameId = e.Data.RightSideStreetNameId ?? segment.RightSideStreetNameId;
                segment.Version = e.Data.Version;
                segment.SetVersion(e.Data.Provenance.Timestamp, segment.OrganizationId);
            }, ct));

        When<IEvent<RoadSegmentAddedToEuropeanRoad>>((context, e, ct) =>
            ModifyRoads(context, e, e.Data.RoadSegmentId, e.Data.RoadSegmentVersion, e.Data.Provenance, segment =>
                Write(segment.EuropeanRoads, e.Data.AttributeId, Origin.Of(e.Data.Provenance), x => x.Number = e.Data.Number), ct));
        When<IEvent<RoadSegmentRemovedFromEuropeanRoad>>((context, e, ct) =>
            ModifyRoads(context, e, e.Data.RoadSegmentId, e.Data.RoadSegmentVersion, e.Data.Provenance, segment =>
                Remove(segment.EuropeanRoads.Where(x => x.Id == e.Data.AttributeId), e.Data.Provenance), ct));
        When<IEvent<RoadSegmentAddedToNationalRoad>>((context, e, ct) =>
            ModifyRoads(context, e, e.Data.RoadSegmentId, e.Data.RoadSegmentVersion, e.Data.Provenance, segment =>
                Write(segment.NationalRoads, e.Data.AttributeId, Origin.Of(e.Data.Provenance), x => x.Number = e.Data.Number), ct));
        When<IEvent<RoadSegmentRemovedFromNationalRoad>>((context, e, ct) =>
            ModifyRoads(context, e, e.Data.RoadSegmentId, e.Data.RoadSegmentVersion, e.Data.Provenance, segment =>
                Remove(segment.NationalRoads.Where(x => x.Id == e.Data.AttributeId), e.Data.Provenance), ct));
        When<IEvent<RoadSegmentAddedToNumberedRoad>>((context, e, ct) =>
            ModifyRoads(context, e, e.Data.RoadSegmentId, e.Data.RoadSegmentVersion, e.Data.Provenance, segment =>
                Write(segment.NumberedRoads, e.Data.AttributeId, Origin.Of(e.Data.Provenance), x => SetNumberedRoad(x, e.Data.Number, e.Data.Direction, e.Data.Ordinal)), ct));
        When<IEvent<RoadSegmentRemovedFromNumberedRoad>>((context, e, ct) =>
            ModifyRoads(context, e, e.Data.RoadSegmentId, e.Data.RoadSegmentVersion, e.Data.Provenance, segment =>
                Remove(segment.NumberedRoads.Where(x => x.Id == e.Data.AttributeId), e.Data.Provenance), ct));

        When<IEvent<RoadSegmentRemoved>>((context, e, ct) =>
            Update(context, e, e.Data.RoadSegmentId, segment =>
            {
                segment.IsRemoved = true;
                segment.SetVersion(e.Data.Provenance);
                Remove(segment.Lanes, e.Data.Provenance);
                Remove(segment.Surfaces, e.Data.Provenance);
                Remove(segment.Widths, e.Data.Provenance);
                Remove(segment.EuropeanRoads, e.Data.Provenance);
                Remove(segment.NationalRoads, e.Data.Provenance);
                Remove(segment.NumberedRoads, e.Data.Provenance);
            }, ct, allowMissing: true));

        // Does not remove the road segment: in the old system it moved to another SqlStreamStore stream when its
        // geometry stopped being outlined, and only the outlined variant was removed.
        When<IEvent<OutlinedRoadSegmentRemoved>>((_, _, _) => Task.CompletedTask);

        // Ingewonnen, or removed along with what was.
        When<IEvent<RoadSegmentWasMigrated>>((context, e, ct) => Delete(context, e, e.Data.RoadSegmentId.ToInt32(), e.Data.Provenance, isRemoved: false, ct));
        When<IEvent<RoadSegmentWasRemovedBecauseOfMigration>>((context, e, ct) => Delete(context, e, e.Data.RoadSegmentId.ToInt32(), e.Data.Provenance, isRemoved: true, ct));
        When<IEvent<RoadSegmentWasRemoved>>((context, e, ct) => Delete(context, e, e.Data.RoadSegmentId.ToInt32(), e.Data.Provenance, isRemoved: true, ct));
    }

    // One set of queries for the whole batch instead of one per event.
    public async Task PrefetchBatchAsync(IntegrationV1Context context, IReadOnlyList<IEvent> events, CancellationToken cancellationToken)
    {
        // Dropped first: a prefetch that fails halfway must not leave behind a claim that the rows are loaded.
        _prefetchedContext.SetTarget(null!);
        _prefetchedIds = [];

        var ids = events
            .Select(RoadSegmentEventId.Of)
            .Where(id => id is not null)
            .Select(id => id!.Value)
            .Distinct()
            .ToArray();
        if (ids.Length == 0)
        {
            return;
        }

        await WithEverything(context).Where(x => ids.Contains(x.Id)).LoadAsync(cancellationToken);

        _prefetchedContext.SetTarget(context);
        _prefetchedIds = [.. ids];
    }
    private static IQueryable<RoadSegmentRecord> WithEverything(IntegrationV1Context context)
    {
        return context.RoadSegments
            .Include(x => x.Lanes)
            .Include(x => x.Surfaces)
            .Include(x => x.Widths)
            .Include(x => x.EuropeanRoads)
            .Include(x => x.NationalRoads)
            .Include(x => x.NumberedRoads)
            .AsSplitQuery();
    }

    private async Task<RoadSegmentRecord?> Find(IntegrationV1Context context, int id, CancellationToken ct)
    {
        // A tracked road segment was either loaded with everything under it or added by this batch.
        var tracked = context.RoadSegments.Local.FindEntry(id);
        if (tracked is not null)
        {
            return tracked.State == EntityState.Deleted ? null : tracked.Entity;
        }

        if (_prefetchedContext.TryGetTarget(out var prefetched) && ReferenceEquals(prefetched, context) && _prefetchedIds.Contains(id))
        {
            return null;
        }

        return await WithEverything(context).SingleOrDefaultAsync(x => x.Id == id, ct);
    }

    // An upsert, because a replay from before the projection-state position delivers a created event again.
    private async Task Add(IntegrationV1Context context, IEvent e, int id, Action<RoadSegmentRecord> write, CancellationToken ct)
    {
        var segment = await Find(context, id, ct);
        if (segment is null)
        {
            segment = new RoadSegmentRecord { Id = id };
            context.RoadSegments.Add(segment);
        }

        segment.IsRemoved = false;
        write(segment);
        context.AddVersion(e, segment);
    }

    private async Task AddOrModify(IntegrationV1Context context, IEvent e, int id, int version, ProvenanceData provenance, Action<RoadSegmentRecord> write, CancellationToken ct)
    {
        var segment = await Find(context, id, ct);
        if (segment is null)
        {
            if (await context.SkipBecauseMigrated<RoadSegmentRecord>(id, Logger, ct))
            {
                return;
            }

            segment = new RoadSegmentRecord { Id = id };
            segment.SetCreatedOn(provenance);
            context.RoadSegments.Add(segment);
        }

        write(segment);
        segment.Version = version;
        segment.SetVersion(provenance);
        context.AddVersion(e, segment);
    }

    private Task Modify(IntegrationV1Context context, IEvent e, int id, int version, ProvenanceData provenance, Action<RoadSegmentRecord> write, CancellationToken ct)
    {
        return Update(context, e, id, segment =>
        {
            write(segment);
            segment.Version = version;
            segment.SetVersion(provenance);
        }, ct);
    }

    // Not every change to a road number made a new version of the road segment.
    private Task ModifyRoads(IntegrationV1Context context, IEvent e, int id, int? version, ProvenanceData provenance, Action<RoadSegmentRecord> write, CancellationToken ct)
    {
        return version is not null
            ? Modify(context, e, id, version.Value, provenance, write, ct)
            : Update(context, e, id, write, ct, allowMissing: true);
    }

    // See IntegrationV1ProjectionExtensions.Update.
    private async Task Update(IntegrationV1Context context, IEvent e, int id, Action<RoadSegmentRecord> write, CancellationToken ct, bool allowMissing = false)
    {
        var segment = await Find(context, id, ct);
        if (segment is null)
        {
            if (await context.SkipBecauseMigrated<RoadSegmentRecord>(id, Logger, ct) || allowMissing)
            {
                return;
            }

            throw IntegrationV1ProjectionExtensions.NotFound<RoadSegmentRecord>(id);
        }

        write(segment);
        context.AddVersion(e, segment);
    }

    // Not flagged is_removed but gone, with everything under it. Most of these events are about a road segment that
    // left before, or never was here. Its versions stay.
    private async Task Delete(IntegrationV1Context context, IEvent e, int id, ProvenanceData provenance, bool isRemoved, CancellationToken ct)
    {
        var segment = await Find(context, id, ct);
        if (segment is null)
        {
            return;
        }

        // What this batch added to the road segment has to be known before it can go along with it.
        context.Entry(segment).DetectChanges();
        context.AddMigratedVersion(e, segment, provenance, isRemoved);
        context.RoadSegments.Remove(segment);
        await context.RememberMigrated<RoadSegmentRecord>(id, ct);
    }

    // Null is "not carried by the event": what the road segment has is kept.
    private static void SetAttributes(RoadSegmentRecord segment, string? status, string? morphology, string? category, string? accessRestriction, MaintenanceAuthority? maintainer)
    {
        if (status is not null)
        {
            var translation = RoadSegmentStatus.Parse(status).Translation;
            segment.StatusId = translation.Identifier;
            segment.StatusLabel = translation.Name;
        }
        if (morphology is not null)
        {
            var translation = RoadSegmentMorphology.Parse(morphology).Translation;
            segment.MorphologyId = translation.Identifier;
            segment.MorphologyLabel = translation.Name;
        }
        if (category is not null)
        {
            var translation = RoadSegmentCategory.Parse(category).Translation;
            segment.CategoryId = translation.Identifier;
            segment.CategoryLabel = translation.Name;
        }
        if (accessRestriction is not null)
        {
            var translation = RoadSegmentAccessRestriction.Parse(accessRestriction).Translation;
            segment.AccessRestrictionId = translation.Identifier;
            segment.AccessRestrictionLabel = translation.Name;
        }
        if (maintainer is not null)
        {
            segment.MaintainerId = maintainer.Code;
        }
    }

    private static void SetMethod(RoadSegmentRecord segment, string method)
    {
        var translation = RoadSegmentGeometryDrawMethod.Parse(method).Translation;
        segment.MethodId = translation.Identifier;
        segment.MethodLabel = translation.Name;
    }

    private static void SetGeometry(RoadSegmentRecord segment, RoadSegmentGeometry geometry, int geometryVersion)
    {
        segment.SetGeometry(geometry.EnsureLambert72().Value.Force2D());
        segment.GeometryVersion = geometryVersion;
    }

    private static void SetDynamicAttributes(RoadSegmentRecord segment, RoadSegmentLaneAttributes[]? lanes, RoadSegmentSurfaceAttributes[]? surfaces, RoadSegmentWidthAttributes[]? widths, ProvenanceData provenance)
    {
        if (lanes is not null)
        {
            Replace(segment.Lanes, lanes, x => x.AttributeId, (record, x) => SetLane(record, x.AsOfGeometryVersion, x.FromPosition, x.ToPosition, x.Count, x.Direction), provenance);
        }
        if (surfaces is not null)
        {
            Replace(segment.Surfaces, surfaces, x => x.AttributeId, (record, x) => SetSurface(record, x.AsOfGeometryVersion, x.FromPosition, x.ToPosition, x.Type), provenance);
        }
        if (widths is not null)
        {
            Replace(segment.Widths, widths, x => x.AttributeId, (record, x) => SetWidth(record, x.AsOfGeometryVersion, x.FromPosition, x.ToPosition, x.Width), provenance);
        }
    }

    private static void SetLane(RoadSegmentLaneRecord record, int asOfGeometryVersion, double from, double to, int count, string direction)
    {
        var translation = RoadSegmentLaneDirection.Parse(direction).Translation;
        SetStretch(record, asOfGeometryVersion, from, to);
        record.Count = count;
        record.DirectionId = translation.Identifier;
        record.DirectionLabel = translation.Name;
    }

    private static void SetSurface(RoadSegmentSurfaceRecord record, int asOfGeometryVersion, double from, double to, string type)
    {
        var translation = RoadSegmentSurfaceType.Parse(type).Translation;
        SetStretch(record, asOfGeometryVersion, from, to);
        record.TypeId = translation.Identifier;
        record.TypeLabel = translation.Name;
    }

    private static void SetWidth(RoadSegmentWidthRecord record, int asOfGeometryVersion, double from, double to, int width)
    {
        SetStretch(record, asOfGeometryVersion, from, to);
        record.Width = width;
        record.WidthLabel = new RoadSegmentWidth(width).ToDutchString();
    }

    private static void SetStretch(RoadSegmentDynamicAttributeRecord record, int asOfGeometryVersion, double from, double to)
    {
        record.AsOfGeometryVersion = asOfGeometryVersion;
        record.FromPosition = from;
        record.ToPosition = to;
    }

    private static void SetNumberedRoad(RoadSegmentNumberedRoadRecord record, string number, string direction, int ordinal)
    {
        var translation = RoadSegmentNumberedRoadDirection.Parse(direction).Translation;
        record.Number = number;
        record.DirectionId = translation.Identifier;
        record.DirectionLabel = translation.Name;
        record.SequenceNumber = ordinal;
    }

    // The event carries all of them: what it does not name anymore is removed.
    private static void Replace<TRecord, T>(List<TRecord> records, IReadOnlyCollection<T> values, Func<T, int> id, Action<TRecord, T> write, ProvenanceData provenance)
        where TRecord : RoadSegmentAttributeRecord, new()
    {
        var ids = values.Select(id).ToHashSet();
        Remove(records.Where(x => !ids.Contains(x.Id)), provenance);

        foreach (var value in values)
        {
            Write(records, id(value), Origin.Of(provenance), record => write(record, value));
        }
    }

    private static void Write<TRecord>(List<TRecord> records, int id, Origin origin, Action<TRecord> write)
        where TRecord : RoadSegmentAttributeRecord, new()
    {
        var record = records.SingleOrDefault(x => x.Id == id);
        if (record is null)
        {
            record = new TRecord { Id = id };
            record.SetCreatedOn(origin.Since);
            records.Add(record);
        }

        record.IsRemoved = false;
        record.IsRemovedByCurrentEvent = false;
        write(record);
        record.SetVersion(origin.Since, origin.OrganizationId);
    }

    private static void Remove(IEnumerable<RoadSegmentAttributeRecord> records, ProvenanceData provenance)
    {
        foreach (var record in records.Where(x => !x.IsRemoved))
        {
            record.IsRemoved = true;
            record.IsRemovedByCurrentEvent = true;
            record.SetVersion(provenance);
        }
    }

    private static Instant ToInstant(DateTime value)
    {
        return Instant.FromDateTimeOffset(new DateTimeOffset(value));
    }

    // Who made something, and when.
    private readonly record struct Origin(Instant Since, string? OrganizationId)
    {
        public static Origin Of(ImportedOriginProperties origin) => new(ToInstant(origin.Since), origin.OrganizationId);
        public static Origin Of(ProvenanceData provenance) => new(provenance.Timestamp, provenance.Operator);
    }
}
