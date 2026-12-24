namespace RoadRegistry.IntegrationV2.Projections;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using JasperFx.Events;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.Extensions.Logging;
using NetTopologySuite.Geometries;
using RoadRegistry.Extensions;
using RoadRegistry.Infrastructure.MartenDb.Projections;
using RoadRegistry.RoadSegment;
using RoadRegistry.ValueObjects;
using Schema;
using Schema.Records;

// Keeps the onterechte validatieknopen and the onterechte gelijkgrondse kruisingen, for the suspicious cases.
//
// Neither follows from one event. Whether a validatieknoop is needed depends on the two road segments it lies between
// and on every road that crosses them; whether a gelijkgrondse kruising is right depends on the traffic the two road
// segments carry where they cross. So this has no handlers: once a batch has been applied it looks at what the batch
// changed, works out which road nodes and junctions that can have an effect on, and decides those again.
//
// The rules are the ones the domain validates with during the inwinning - the same geometry helpers, the same
// tolerances - so that what is reported here is what would have been refused there.
public class UnjustifiedObjectsIntegrationV2Projection : RunnerDbContextRoadNetworkChangesProjection<IntegrationV2Context>,
    IBatchCompletingRoadNetworkChangesProjection<IntegrationV2Context>
{
    private static readonly VerificationContextTolerances Tolerances = VerificationContextTolerances.Default;
    private static readonly int Validatieknoop = RoadNodeTypeV2.Validatieknoop.Translation.Identifier;
    private static readonly int Gerealiseerd = RoadSegmentStatusV2.Gerealiseerd.Translation.Identifier;

    // Heen, terug and beide: traffic of the type is allowed, in whichever direction.
    private static readonly int[] TrafficAllowed =
    [
        RoadSegmentTrafficDirection.Forward.Translation.Identifier,
        RoadSegmentTrafficDirection.Backward.Translation.Identifier,
        RoadSegmentTrafficDirection.Both.Translation.Identifier
    ];

    public async Task CompleteBatchAsync(IntegrationV2Context context, IReadOnlyList<IEvent> events, CancellationToken cancellationToken)
    {
        // The handlers change tracked rows without telling the change tracker, the driver only looks for changes right
        // before it saves.
        context.ChangeTracker.DetectChanges();

        var roadNodes = Changed<RoadNodeRecord>(context);
        var roadSegments = Changed<RoadSegmentRecord>(context);
        var gradeJunctions = Changed<GradeJunctionRecord>(context);
        if (roadNodes.Count == 0 && roadSegments.Count == 0 && gradeJunctions.Count == 0)
        {
            return;
        }

        var detectedOn = events
            .Select(x => x.Data)
            .OfType<IMartenEvent>()
            .LastOrDefault()?.Provenance.Timestamp.ToDateTimeOffset() ?? events[^1].Timestamp;

        await DecideValidationRoadNodes(context, roadNodes, roadSegments, detectedOn, cancellationToken);
        await DecideGradeJunctions(context, roadSegments, gradeJunctions, detectedOn, cancellationToken);
    }

    private async Task DecideValidationRoadNodes(
        IntegrationV2Context context,
        IReadOnlyList<EntityEntry<RoadNodeRecord>> changedRoadNodes,
        IReadOnlyList<EntityEntry<RoadSegmentRecord>> changedRoadSegments,
        DateTimeOffset detectedOn,
        CancellationToken ct)
    {
        // Every road node the batch can have changed the answer for. Too many is fine, they are decided again below; too
        // few leaves a row that is no longer true.
        var candidateIds = changedRoadNodes.Select(x => x.Entity.Id).ToHashSet();

        foreach (var entry in changedRoadSegments.Where(x => IsAddedOrChangedIn(x, nameof(RoadSegmentRecord.Geometry), nameof(RoadSegmentRecord.StatusId),
                     nameof(RoadSegmentRecord.IsRemoved), nameof(RoadSegmentRecord.StartNodeId), nameof(RoadSegmentRecord.EndNodeId))))
        {
            // The road nodes of the road segment itself, the ones it had included.
            Add(candidateIds, entry.Entity.StartNodeId, entry.Entity.EndNodeId);
            if (entry.State == EntityState.Modified)
            {
                Add(candidateIds, entry.Property(x => x.StartNodeId).OriginalValue, entry.Property(x => x.EndNodeId).OriginalValue);
            }

            // And the road nodes of every road it crosses or crossed: this road segment is the other road that may or may
            // not cross those twice. The database still has them as they were before the batch; the ones the batch
            // changed are in here on their own account.
            foreach (var geometry in GeometriesOf(entry))
            {
                var crossed = await context.RoadSegments
                    .AsNoTracking()
                    .Where(x => !x.IsRemoved && x.Geometry.Intersects(geometry))
                    .Select(x => new { x.StartNodeId, x.EndNodeId })
                    .ToListAsync(ct);
                foreach (var roadSegment in crossed)
                {
                    Add(candidateIds, roadSegment.StartNodeId, roadSegment.EndNodeId);
                }
            }
        }

        if (candidateIds.Count == 0)
        {
            return;
        }

        var existing = (await Current(context, context.UnjustifiedValidationRoadNodes.Where(x => candidateIds.Contains(x.RoadNodeId)), x => candidateIds.Contains(x.RoadNodeId), ct))
            .ToDictionary(x => x.RoadNodeId);

        var validationNodeIds = (await Current(context, context.RoadNodes.Where(x => candidateIds.Contains(x.Id)), x => candidateIds.Contains(x.Id), ct))
            .Where(x => !x.IsRemoved && x.TypeId == Validatieknoop && !x.Grensknoop)
            .Select(x => x.Id)
            .ToHashSet();

        var connected = validationNodeIds.Count == 0
            ? []
            : await Current(context,
                context.RoadSegments.Where(x => (x.StartNodeId != null && validationNodeIds.Contains(x.StartNodeId.Value)) || (x.EndNodeId != null && validationNodeIds.Contains(x.EndNodeId.Value))),
                x => !x.IsRemoved && ((x.StartNodeId is not null && validationNodeIds.Contains(x.StartNodeId.Value)) || (x.EndNodeId is not null && validationNodeIds.Contains(x.EndNodeId.Value))),
                ct);

        foreach (var roadNodeId in candidateIds)
        {
            (RoadSegmentRecord First, RoadSegmentRecord Second)? unjustified = null;
            if (validationNodeIds.Contains(roadNodeId))
            {
                var roadSegments = connected
                    .Where(x => x.StartNodeId == roadNodeId || x.EndNodeId == roadNodeId)
                    .OrderBy(x => x.Id)
                    .ToList();
                if (roadSegments.Count == 2 && !await IsNeeded(context, roadNodeId, roadSegments[0], roadSegments[1], ct))
                {
                    unjustified = (roadSegments[0], roadSegments[1]);
                }
            }

            existing.TryGetValue(roadNodeId, out var record);
            if (unjustified is null)
            {
                if (record is not null)
                {
                    context.UnjustifiedValidationRoadNodes.Remove(record);
                }

                continue;
            }

            if (record is null)
            {
                context.UnjustifiedValidationRoadNodes.Add(new UnjustifiedValidationRoadNodeRecord
                {
                    RoadNodeId = roadNodeId,
                    RoadSegmentId1 = unjustified.Value.First.Id,
                    RoadSegmentId2 = unjustified.Value.Second.Id,
                    DetectedOnTimestamp = detectedOn
                });
            }
            else if (record.RoadSegmentId1 != unjustified.Value.First.Id || record.RoadSegmentId2 != unjustified.Value.Second.Id)
            {
                record.RoadSegmentId1 = unjustified.Value.First.Id;
                record.RoadSegmentId2 = unjustified.Value.Second.Id;
                record.DetectedOnTimestamp = detectedOn;
            }
        }
    }

    // RoadNode.RoadNodePreventsInvalidRoadSegmentGeometry, on the rows of the read model: the road node is needed when the
    // two road segments could not be one road.
    private async Task<bool> IsNeeded(IntegrationV2Context context, int roadNodeId, RoadSegmentRecord first, RoadSegmentRecord second, CancellationToken ct)
    {
        var firstLine = LineOf(first.Geometry);
        var secondLine = LineOf(second.Geometry);
        if (firstLine is null || secondLine is null)
        {
            // Nothing to merge, so nothing to report either.
            return true;
        }

        // The first one run towards the road node, the second one away from it.
        var towards = first.EndNodeId == roadNodeId ? firstLine.Coordinates : firstLine.Coordinates.Reverse().ToArray();
        var away = second.StartNodeId == roadNodeId ? secondLine.Coordinates : secondLine.Coordinates.Reverse().ToArray();

        try
        {
            var merged = RoadSegmentGeometryHelper.MergeGeometries(towards, away, towards[0], towards[^1], away[^1], first.Geometry.SRID);

            // What the road says about itself first: that needs no other roads to be read.
            if (RoadSegmentGeometryHelper.MergedGeometryNeedsRoadNode(merged, [], Tolerances))
            {
                return true;
            }

            // Only the roads that are actually there, the same as the domain: crossings are a statement about gerealiseerde
            // roads.
            var others = (await Current(context,
                    context.RoadSegments.Where(x => !x.IsRemoved && x.StatusId == Gerealiseerd && x.Geometry.Intersects(merged)),
                    x => !x.IsRemoved && x.StatusId == Gerealiseerd && x.Geometry.Intersects(merged),
                    ct))
                .Where(x => x.Id != first.Id && x.Id != second.Id)
                .Select(x => LineOf(x.Geometry))
                .Where(x => x is not null)
                .Select(x => new MultiLineString([x!]) { SRID = merged.SRID });

            return RoadSegmentGeometryHelper.MergedGeometryNeedsRoadNode(merged, others, Tolerances);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // A geometry the helpers cannot make sense of must not stop the read model. Not reported, and said out loud.
            Logger?.LogError(ex, "Could not decide whether validatieknoop {RoadNodeId} between road segments {RoadSegmentId1} and {RoadSegmentId2} is needed; it is not reported as unjustified.",
                roadNodeId, first.Id, second.Id);
            return true;
        }
    }

    private async Task DecideGradeJunctions(
        IntegrationV2Context context,
        IReadOnlyList<EntityEntry<RoadSegmentRecord>> changedRoadSegments,
        IReadOnlyList<EntityEntry<GradeJunctionRecord>> changedGradeJunctions,
        DateTimeOffset detectedOn,
        CancellationToken ct)
    {
        var changedRoadSegmentIds = changedRoadSegments
            .Where(x => IsAddedOrChangedIn(x, nameof(RoadSegmentRecord.Geometry), nameof(RoadSegmentRecord.Attributes), nameof(RoadSegmentRecord.IsRemoved)))
            .Select(x => x.Entity.Id)
            .ToHashSet();

        var gradeJunctions = changedGradeJunctions.Select(x => x.Entity).ToList();
        if (changedRoadSegmentIds.Count > 0)
        {
            gradeJunctions = gradeJunctions
                .Concat(await Current(context,
                    context.GradeJunctions.Where(x => changedRoadSegmentIds.Contains(x.RoadSegmentId1) || changedRoadSegmentIds.Contains(x.RoadSegmentId2)),
                    x => changedRoadSegmentIds.Contains(x.RoadSegmentId1) || changedRoadSegmentIds.Contains(x.RoadSegmentId2),
                    ct))
                .Distinct()
                .ToList();
        }

        if (gradeJunctions.Count == 0)
        {
            return;
        }

        var gradeJunctionIds = gradeJunctions.Select(x => x.Id).ToHashSet();
        var existing = (await Current(context, context.UnjustifiedGradeJunctions.Where(x => gradeJunctionIds.Contains(x.GradeJunctionId)), x => gradeJunctionIds.Contains(x.GradeJunctionId), ct))
            .ToDictionary(x => x.GradeJunctionId);

        var roadSegmentIds = gradeJunctions.SelectMany(x => new[] { x.RoadSegmentId1, x.RoadSegmentId2 }).ToHashSet();
        var roadSegments = (await Current(context, context.RoadSegments.Where(x => roadSegmentIds.Contains(x.Id)), x => roadSegmentIds.Contains(x.Id), ct))
            .Where(x => !x.IsRemoved)
            .ToDictionary(x => x.Id);

        foreach (var gradeJunction in gradeJunctions)
        {
            var unjustified = !gradeJunction.IsRemoved
                              && roadSegments.TryGetValue(gradeJunction.RoadSegmentId1, out var first)
                              && roadSegments.TryGetValue(gradeJunction.RoadSegmentId2, out var second)
                              && HasTrafficOverlap(first, second, gradeJunction.Geometry);

            existing.TryGetValue(gradeJunction.Id, out var record);
            if (!unjustified)
            {
                if (record is not null)
                {
                    context.UnjustifiedGradeJunctions.Remove(record);
                }

                continue;
            }

            if (record is null)
            {
                context.UnjustifiedGradeJunctions.Add(new UnjustifiedGradeJunctionRecord
                {
                    GradeJunctionId = gradeJunction.Id,
                    RoadSegmentId1 = gradeJunction.RoadSegmentId1,
                    RoadSegmentId2 = gradeJunction.RoadSegmentId2,
                    DetectedOnTimestamp = detectedOn
                });
            }
            else if (record.RoadSegmentId1 != gradeJunction.RoadSegmentId1 || record.RoadSegmentId2 != gradeJunction.RoadSegmentId2)
            {
                record.RoadSegmentId1 = gradeJunction.RoadSegmentId1;
                record.RoadSegmentId2 = gradeJunction.RoadSegmentId2;
                record.DetectedOnTimestamp = detectedOn;
            }
        }
    }

    // RoadSegment.HasTrafficOverlap, on the rows of the read model: cars, bikes or pedestrians are allowed on both road
    // segments where they cross. Niet gekend is not allowed, here as there.
    private static bool HasTrafficOverlap(RoadSegmentRecord first, RoadSegmentRecord second, Geometry junction)
    {
        if (junction is not Point point)
        {
            return false;
        }

        var firstAccess = AccessAt(first, point);
        var secondAccess = AccessAt(second, point);

        return (firstAccess.Car && secondAccess.Car)
               || (firstAccess.Bike && secondAccess.Bike)
               || (firstAccess.Pedestrian && secondAccess.Pedestrian);
    }

    private static (bool Car, bool Bike, bool Pedestrian) AccessAt(RoadSegmentRecord roadSegment, Point point)
    {
        var line = LineOf(roadSegment.Geometry);
        if (line is null || line.Distance(point) > Tolerances.GeometryTolerance)
        {
            return (false, false, false);
        }

        var position = RoadSegmentGeometryHelper.FindPositionAlongLine(line, point, Tolerances);
        if (position is null)
        {
            return (false, false, false);
        }

        return (
            IsAllowedAt(roadSegment.Attributes.CarTrafficDirection, position.Value),
            IsAllowedAt(roadSegment.Attributes.BikeTrafficDirection, position.Value),
            IsAllowedAt(roadSegment.Attributes.PedestrianTrafficDirection, position.Value));
    }

    private static bool IsAllowedAt(IReadOnlyList<RoadSegmentAttributeValue<int>> values, double position)
    {
        return values
            .Where(x => position.IsReasonablyGreaterThan(x.FromPosition, Tolerances) && position.IsReasonablyLessOrEqualThan(x.ToPosition, Tolerances))
            .Any(x => TrafficAllowed.Contains(x.Value));
    }

    private static List<EntityEntry<T>> Changed<T>(IntegrationV2Context context)
        where T : class
    {
        return context.ChangeTracker.Entries<T>()
            .Where(x => x.State is EntityState.Added or EntityState.Modified)
            .ToList();
    }

    private static bool IsAddedOrChangedIn<T>(EntityEntry<T> entry, params string[] properties)
        where T : class
    {
        return entry.State == EntityState.Added || properties.Any(x => entry.Property(x).IsModified);
    }

    // The geometry of a road segment as it is and, when the batch changed it, as it was.
    private static IEnumerable<Geometry> GeometriesOf(EntityEntry<RoadSegmentRecord> entry)
    {
        if (entry.Entity.Geometry is not null)
        {
            yield return entry.Entity.Geometry;
        }

        var geometry = entry.Property(x => x.Geometry);
        if (entry.State == EntityState.Modified && geometry.IsModified && geometry.OriginalValue is not null)
        {
            yield return geometry.OriginalValue;
        }
    }

    // The rows as the batch leaves them: what the database has, in the state the change tracker holds it in, together
    // with what the batch added and has not been saved yet. A query returns the tracked row for a row that is tracked,
    // with the changes of the batch on it, so the predicate is asked again of what comes back.
    private static async Task<List<T>> Current<T>(IntegrationV2Context context, IQueryable<T> query, Func<T, bool> predicate, CancellationToken ct)
        where T : class
    {
        var fromDatabase = await query.ToListAsync(ct);

        return fromDatabase
            .Concat(context.ChangeTracker.Entries<T>().Where(x => x.State == EntityState.Added).Select(x => x.Entity))
            .Concat(context.ChangeTracker.Entries<T>().Where(x => x.State == EntityState.Modified).Select(x => x.Entity))
            .Distinct()
            .Where(x => context.Entry(x).State != EntityState.Deleted)
            .Where(predicate)
            .ToList();
    }

    private static LineString? LineOf(Geometry? geometry)
    {
        return geometry switch
        {
            LineString line when line.NumPoints >= 2 => line,
            MultiLineString { NumGeometries: 1 } lines when lines.GetGeometryN(0).NumPoints >= 2 => (LineString)lines.GetGeometryN(0),
            _ => null
        };
    }

    private static void Add(HashSet<int> ids, params int?[] values)
    {
        foreach (var value in values)
        {
            if (value is not null)
            {
                ids.Add(value.Value);
            }
        }
    }
}
