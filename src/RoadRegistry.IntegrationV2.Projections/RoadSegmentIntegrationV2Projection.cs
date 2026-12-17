namespace RoadRegistry.IntegrationV2.Projections;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Be.Vlaanderen.Basisregisters.GrAr.Provenance;
using JasperFx.Events;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RoadRegistry.Extensions;
using RoadRegistry.Infrastructure.MartenDb.Projections;
using RoadRegistry.RoadSegment.Events.V2;
using RoadRegistry.RoadSegment.ValueObjects;
using RoadRegistry.ValueObjects;
using Schema;
using Schema.Records;

public class RoadSegmentIntegrationV2Projection : RunnerDbContextRoadNetworkChangesProjection<IntegrationV2Context>,
    IBatchPrefetchingRoadNetworkChangesProjection<IntegrationV2Context>
{
    // Which road segments this batch loaded, and into which context. Weak, because this projection outlives the context.
    private readonly WeakReference<IntegrationV2Context> _prefetchedContext = new(null!);
    private HashSet<int> _prefetchedIds = [];

    public RoadSegmentIntegrationV2Projection()
    {
        When<IEvent<RoadSegmentWasAdded>>((context, e, ct) =>
            Create(context, e.Data.RoadSegmentId.ToInt32(), e.Data.Provenance, segment =>
            {
                SetRoadSegment(segment, e.Data.Geometry, e.Data.Status, e.Data.GeometryDrawMethod, e.Data.StartNodeId, e.Data.EndNodeId);
                SetAttributes(segment, e.Data.Morphology, e.Data.Category, e.Data.AccessRestriction, e.Data.SurfaceType, e.Data.StreetNameId,
                    e.Data.MaintenanceAuthorityId, e.Data.CarTrafficDirection, e.Data.BikeTrafficDirection, e.Data.PedestrianTrafficDirection);
                SetRoads(segment, e.Data.EuropeanRoadNumbers, e.Data.NationalRoadNumbers);
            }, ct));

        When<IEvent<RoadSegmentWasMigrated>>((context, e, ct) =>
            Create(context, e.Data.RoadSegmentId.ToInt32(), e.Data.Provenance, segment =>
            {
                SetRoadSegment(segment, e.Data.Geometry, e.Data.Status, e.Data.GeometryDrawMethod, e.Data.StartNodeId, e.Data.EndNodeId);
                SetAttributes(segment, e.Data.Morphology, e.Data.Category, e.Data.AccessRestriction, e.Data.SurfaceType, e.Data.StreetNameId,
                    e.Data.MaintenanceAuthorityId, e.Data.CarTrafficDirection, e.Data.BikeTrafficDirection, e.Data.PedestrianTrafficDirection);
                SetRoads(segment, e.Data.EuropeanRoadNumbers, e.Data.NationalRoadNumbers);
            }, ct));

        When<IEvent<RoadSegmentWasMerged>>((context, e, ct) =>
            Create(context, e.Data.RoadSegmentId.ToInt32(), e.Data.Provenance, segment =>
            {
                SetRoadSegment(segment, e.Data.Geometry, e.Data.Status, e.Data.GeometryDrawMethod, e.Data.StartNodeId, e.Data.EndNodeId);
                SetAttributes(segment, e.Data.Morphology, e.Data.Category, e.Data.AccessRestriction, e.Data.SurfaceType, e.Data.StreetNameId,
                    e.Data.MaintenanceAuthorityId, e.Data.CarTrafficDirection, e.Data.BikeTrafficDirection, e.Data.PedestrianTrafficDirection);
                SetRoads(segment, e.Data.EuropeanRoadNumbers, e.Data.NationalRoadNumbers);
            }, ct));

        When<IEvent<OutlinedRoadSegmentWasAdded>>((context, e, ct) =>
            Create(context, e.Data.RoadSegmentId.ToInt32(), e.Data.Provenance, segment =>
            {
                SetRoadSegment(segment, e.Data.Geometry, e.Data.Status, RoadSegmentGeometryDrawMethodV2.Ingeschetst, null, null);
                SetAttributes(segment, e.Data.Morphology, e.Data.Category, e.Data.AccessRestriction, e.Data.SurfaceType, e.Data.StreetNameId,
                    e.Data.MaintenanceAuthorityId, e.Data.CarTrafficDirection, e.Data.BikeTrafficDirection, e.Data.PedestrianTrafficDirection);
                SetRoads(segment, [], []);
            }, ct));

        // Carries only what changed.
        When<IEvent<RoadSegmentWasChanged>>((context, e, ct) =>
            Change(context, e.Data.RoadSegmentId.ToInt32(), e.Data.Provenance, segment =>
            {
                if (e.Data.Geometry is not null)
                {
                    SetGeometry(segment, e.Data.Geometry);
                }
                if (e.Data.NodeIds is not null)
                {
                    SetNodes(segment, e.Data.NodeIds.Start, e.Data.NodeIds.End);
                }
                SetAttributes(segment, e.Data.Morphology, e.Data.Category, e.Data.AccessRestriction, e.Data.SurfaceType, e.Data.StreetNameId,
                    e.Data.MaintenanceAuthorityId, e.Data.CarTrafficDirection, e.Data.BikeTrafficDirection, e.Data.PedestrianTrafficDirection);
            }, ct));

        // Without modifications the road segment itself is not one of the parts; it is retired by an event of its own.
        When<IEvent<RoadSegmentWasSplit>>((context, e, ct) =>
        {
            var modifications = e.Data.Modifications;
            if (modifications is null)
            {
                return Task.CompletedTask;
            }

            return Change(context, e.Data.RoadSegmentId.ToInt32(), e.Data.Provenance, segment =>
            {
                SetGeometry(segment, modifications.Geometry);
                SetNodes(segment, modifications.StartNodeId, modifications.EndNodeId);
                SetAttributes(segment, modifications.Morphology, modifications.Category, modifications.AccessRestriction, modifications.SurfaceType, modifications.StreetNameId,
                    modifications.MaintenanceAuthorityId, modifications.CarTrafficDirection, modifications.BikeTrafficDirection, modifications.PedestrianTrafficDirection);
            }, ct);
        });

        // Every status change has an event of its own; what it does to the road segment follows from its shape.
        When<IEvent<RoadSegmentWasRealizedFromPlanned>>((context, e, ct) => Connect(context, e.Data, ct));
        When<IEvent<RoadSegmentWasRealizedFromOutOfUse>>((context, e, ct) => Connect(context, e.Data, ct));
        When<IEvent<RoadSegmentWasCorrectedFromHistorizedToRealized>>((context, e, ct) => Connect(context, e.Data, ct));

        When<IEvent<RoadSegmentWasCorrectedFromRealizedToPlanned>>((context, e, ct) => Disconnect(context, e.Data, ct));
        When<IEvent<RoadSegmentWasTakenOutOfUseFromRealized>>((context, e, ct) => Disconnect(context, e.Data, ct));
        When<IEvent<RoadSegmentWasHistorizedFromRealized>>((context, e, ct) => Disconnect(context, e.Data, ct));

        When<IEvent<RoadSegmentWasHistorizedFromOutOfUse>>((context, e, ct) => ChangeStatus(context, e.Data, ct));
        When<IEvent<RoadSegmentWasCorrectedFromNotRealizedToPlanned>>((context, e, ct) => ChangeStatus(context, e.Data, ct));
        When<IEvent<RoadSegmentWasCorrectedFromHistorizedToOutOfUse>>((context, e, ct) => ChangeStatus(context, e.Data, ct));
        When<IEvent<RoadSegmentWasNotRealizedFromPlanned>>((context, e, ct) => ChangeStatus(context, e.Data, ct));
        When<IEvent<RoadSegmentWasHistorizedFromPlanned>>((context, e, ct) => ChangeStatus(context, e.Data, ct));
        When<IEvent<RoadSegmentWasHistorizedFromNotRealized>>((context, e, ct) => ChangeStatus(context, e.Data, ct));
        When<IEvent<RoadSegmentWasCorrectedFromHistorizedToPlanned>>((context, e, ct) => ChangeStatus(context, e.Data, ct));

        When<IEvent<RoadSegmentWasMeasured>>((context, e, ct) =>
            Change(context, e.Data.RoadSegmentId.ToInt32(), e.Data.Provenance, segment => SetMethod(segment, RoadSegmentGeometryDrawMethodV2.Ingemeten), ct));
        When<IEvent<RoadSegmentWasCorrectedToOutlined>>((context, e, ct) =>
            Change(context, e.Data.RoadSegmentId.ToInt32(), e.Data.Provenance, segment => SetMethod(segment, RoadSegmentGeometryDrawMethodV2.Ingeschetst), ct));

        // Also reaches road segments that were removed before (GAWR-7784); those stay removed.
        When<IEvent<RoadSegmentStreetNameWasUnlinked>>((context, e, ct) =>
            Change(context, e.Data.RoadSegmentId.ToInt32(), e.Data.Provenance, segment => SetStreetNames(segment, e.Data.StreetNameIdAttributeValues), ct));
        When<IEvent<RoadSegmentStreetNameWasRelinked>>((context, e, ct) =>
            Change(context, e.Data.RoadSegmentId.ToInt32(), e.Data.Provenance, segment => SetStreetNames(segment, e.Data.StreetNameIdAttributeValues), ct));

        When<IEvent<RoadSegmentWasRemoved>>((context, e, ct) =>
            Change(context, e.Data.RoadSegmentId.ToInt32(), e.Data.Provenance, Remove, ct));
        When<IEvent<RoadSegmentWasRemovedBecauseOfMigration>>((context, e, ct) =>
            RemoveIfPresent(context, e.Data.RoadSegmentId.ToInt32(), e.Data.Provenance, ct));

        // Nothing to do: the RoadSegmentWasMigrated that follows the correction takes the removal back.
        When<IEvent<RoadSegmentRemovalWasCorrectedBecauseOfMigration>>((_, _, _) => Task.CompletedTask);

        // Retired is not removed: the road segment stays, gehistoreerd and without road nodes.
        When<IEvent<RoadSegmentWasRetiredBecauseOfMerger>>((context, e, ct) =>
            Change(context, e.Data.RoadSegmentId.ToInt32(), e.Data.Provenance, Retire, ct));
        When<IEvent<RoadSegmentWasRetiredBecauseOfSplit>>((context, e, ct) =>
            Change(context, e.Data.RoadSegmentId.ToInt32(), e.Data.Provenance, Retire, ct));

        When<IEvent<RoadSegmentWasAddedToEuropeanRoad>>((context, e, ct) =>
            Change(context, e.Data.RoadSegmentId.ToInt32(), e.Data.Provenance, segment =>
                segment.DynamicAttributes = segment.DynamicAttributes with { EuropeanRoads = With(segment.DynamicAttributes.EuropeanRoads, e.Data.Number.ToString()) }, ct));
        When<IEvent<RoadSegmentWasRemovedFromEuropeanRoad>>((context, e, ct) =>
            Change(context, e.Data.RoadSegmentId.ToInt32(), e.Data.Provenance, segment =>
                segment.DynamicAttributes = segment.DynamicAttributes with { EuropeanRoads = Without(segment.DynamicAttributes.EuropeanRoads, e.Data.Number.ToString()) }, ct));
        When<IEvent<RoadSegmentWasAddedToNationalRoad>>((context, e, ct) =>
            Change(context, e.Data.RoadSegmentId.ToInt32(), e.Data.Provenance, segment =>
                segment.DynamicAttributes = segment.DynamicAttributes with { NationalRoads = With(segment.DynamicAttributes.NationalRoads, e.Data.Number.ToString()) }, ct));
        When<IEvent<RoadSegmentWasRemovedFromNationalRoad>>((context, e, ct) =>
            Change(context, e.Data.RoadSegmentId.ToInt32(), e.Data.Provenance, segment =>
                segment.DynamicAttributes = segment.DynamicAttributes with { NationalRoads = Without(segment.DynamicAttributes.NationalRoads, e.Data.Number.ToString()) }, ct));
    }

    // One query for the whole batch instead of one per event.
    public async Task PrefetchBatchAsync(IntegrationV2Context context, IReadOnlyList<IEvent> events, CancellationToken cancellationToken)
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

        await context.RoadSegments.Where(x => ids.Contains(x.Id)).LoadAsync(cancellationToken);

        _prefetchedContext.SetTarget(context);
        _prefetchedIds = [.. ids];
    }

    private async Task<RoadSegmentRecord?> Find(IntegrationV2Context context, int id, CancellationToken ct)
    {
        var tracked = context.RoadSegments.Local.FindEntry(id)?.Entity;
        if (tracked is not null)
        {
            return tracked;
        }

        if (_prefetchedContext.TryGetTarget(out var prefetched) && ReferenceEquals(prefetched, context) && _prefetchedIds.Contains(id))
        {
            return null;
        }

        return await context.RoadSegments.SingleOrDefaultAsync(x => x.Id == id, ct);
    }

    // For an event that carries the whole road segment. An upsert, because a replay from before the projection-state
    // position delivers a created event again. A road segment that is collected again is not removed anymore.
    private async Task Create(IntegrationV2Context context, int id, ProvenanceData provenance, Action<RoadSegmentRecord> write, CancellationToken ct)
    {
        var segment = await Find(context, id, ct);
        if (segment is null)
        {
            segment = new RoadSegmentRecord { Id = id };
            segment.SetCreatedOn(provenance);
            context.RoadSegments.Add(segment);
        }

        segment.IsRemoved = false;
        write(segment);
        segment.SetVersion(provenance);
    }

    private async Task Change(IntegrationV2Context context, int id, ProvenanceData provenance, Action<RoadSegmentRecord> write, CancellationToken ct)
    {
        var segment = await Find(context, id, ct);
        if (segment is null)
        {
            // There is nothing to apply the change to, and the event does not carry the rest of the road segment.
            Logger?.LogWarning("Road segment {RoadSegmentId} is changed but is not in the integration database.", id);
            return;
        }

        write(segment);
        segment.SetVersion(provenance);
    }

    // A road segment that was not ingewonnen before has no row here to flag, which is as it should be.
    private async Task RemoveIfPresent(IntegrationV2Context context, int id, ProvenanceData provenance, CancellationToken ct)
    {
        var segment = await Find(context, id, ct);
        if (segment is not null)
        {
            Remove(segment);
            segment.SetVersion(provenance);
        }
    }

    // Becomes part of the network: the event carries the road segment as it was realized.
    private Task Connect(IntegrationV2Context context, IRoadSegmentWasConnectedEvent e, CancellationToken ct)
    {
        return Change(context, e.RoadSegmentId.ToInt32(), e.Provenance, segment =>
        {
            SetStatus(segment, RoadSegmentStatusChange.ForEvent(e).To);
            SetGeometry(segment, e.Geometry);
            SetNodes(segment, e.StartNodeId, e.EndNodeId);
            SetAttributes(segment, e.Morphology, e.Category, e.AccessRestriction, e.SurfaceType, e.StreetNameId,
                e.MaintenanceAuthorityId, e.CarTrafficDirection, e.BikeTrafficDirection, e.PedestrianTrafficDirection);
        }, ct);
    }

    // Leaves the network, and with it its road nodes.
    private Task Disconnect(IntegrationV2Context context, IRoadSegmentWasDisconnectedEvent e, CancellationToken ct)
    {
        return Change(context, e.RoadSegmentId.ToInt32(), e.Provenance, segment =>
        {
            SetStatus(segment, RoadSegmentStatusChange.ForEvent(e).To);
            SetNodes(segment, null, null);
        }, ct);
    }

    private Task ChangeStatus(IntegrationV2Context context, IRoadSegmentUnconnectedStatusChangeEvent e, CancellationToken ct)
    {
        return Change(context, e.RoadSegmentId.ToInt32(), e.Provenance, segment => SetStatus(segment, RoadSegmentStatusChange.ForEvent(e).To), ct);
    }

    private static void Retire(RoadSegmentRecord segment)
    {
        SetStatus(segment, RoadSegmentStatusV2.Gehistoreerd);
        SetNodes(segment, null, null);
    }

    // The attributes are kept, the street names among them: the suspicious cases count a removed road segment as linked
    // to its street names.
    private static void Remove(RoadSegmentRecord segment)
    {
        segment.IsRemoved = true;
    }

    private static void SetRoadSegment(RoadSegmentRecord segment, RoadSegmentGeometry geometry, RoadSegmentStatusV2 status, RoadSegmentGeometryDrawMethodV2 method, RoadNodeId? startNodeId, RoadNodeId? endNodeId)
    {
        SetGeometry(segment, geometry);
        SetStatus(segment, status);
        SetMethod(segment, method);
        SetNodes(segment, startNodeId, endNodeId);
    }

    private static void SetGeometry(RoadSegmentRecord segment, RoadSegmentGeometry geometry)
    {
        segment.SetGeometry(geometry.EnsureLambert08().RoundToCm().Value.Force2D());
    }

    private static void SetStatus(RoadSegmentRecord segment, RoadSegmentStatusV2 status)
    {
        segment.StatusId = status.Translation.Identifier;
        segment.StatusLabel = status.Translation.Name;
    }

    private static void SetMethod(RoadSegmentRecord segment, RoadSegmentGeometryDrawMethodV2 method)
    {
        segment.MethodId = method.Translation.Identifier;
        segment.MethodLabel = method.Translation.Name;
    }

    private static void SetNodes(RoadSegmentRecord segment, RoadNodeId? startNodeId, RoadNodeId? endNodeId)
    {
        segment.StartNodeId = startNodeId?.ToInt32();
        segment.EndNodeId = endNodeId?.ToInt32();
    }

    // Null is "not carried by the event": what the road segment has is kept.
    private static void SetAttributes(RoadSegmentRecord segment,
        RoadSegmentDynamicAttributeValues<RoadSegmentMorphologyV2>? morphology,
        RoadSegmentDynamicAttributeValues<RoadSegmentCategoryV2>? category,
        RoadSegmentDynamicAttributeValues<RoadSegmentAccessRestrictionV2>? accessRestriction,
        RoadSegmentDynamicAttributeValues<RoadSegmentSurfaceTypeV2>? surfaceType,
        RoadSegmentDynamicAttributeValues<StreetNameLocalId>? streetName,
        RoadSegmentDynamicAttributeValues<OrganizationId>? maintainer,
        RoadSegmentDynamicAttributeValues<RoadSegmentTrafficDirection>? car,
        RoadSegmentDynamicAttributeValues<RoadSegmentTrafficDirection>? bike,
        RoadSegmentDynamicAttributeValues<RoadSegmentPedestrianTrafficDirection>? pedestrian)
    {
        var current = segment.DynamicAttributes;
        segment.DynamicAttributes = current with
        {
            Morphologies = Build(morphology, (x, from, to) => new RoadSegmentMorphologyAttribute
            {
                FromPosition = from,
                ToPosition = to,
                MorphologyId = x.Value.Translation.Identifier,
                MorphologyLabel = x.Value.Translation.Name
            }) ?? current.Morphologies,
            Categories = Build(category, (x, from, to) => new RoadSegmentCategoryAttribute
            {
                FromPosition = from,
                ToPosition = to,
                CategoryId = x.Value.Translation.Identifier,
                CategoryLabel = x.Value.Translation.Name
            }) ?? current.Categories,
            AccessRestrictions = Build(accessRestriction, (x, from, to) => new RoadSegmentAccessRestrictionAttribute
            {
                FromPosition = from,
                ToPosition = to,
                AccessRestrictionId = x.Value.Translation.Identifier,
                AccessRestrictionLabel = x.Value.Translation.Name
            }) ?? current.AccessRestrictions,
            Surfaces = Build(surfaceType, (x, from, to) => new RoadSegmentSurfaceAttribute
            {
                FromPosition = from,
                ToPosition = to,
                SurfaceTypeId = x.Value.Translation.Identifier,
                SurfaceTypeLabel = x.Value.Translation.Name
            }) ?? current.Surfaces,
            StreetNames = BuildStreetNames(streetName) ?? current.StreetNames,
            Maintainers = Build(maintainer, (x, from, to) => new RoadSegmentMaintainerAttribute
            {
                FromPosition = from,
                ToPosition = to,
                SideId = x.Side.Translation.Identifier,
                SideLabel = x.Side.Translation.Name,
                MaintainerId = x.Value.ToString()
            }) ?? current.Maintainers,
            CarTrafficDirections = BuildTrafficDirections(car) ?? current.CarTrafficDirections,
            BikeTrafficDirections = BuildTrafficDirections(bike) ?? current.BikeTrafficDirections,
            PedestrianTrafficDirections = Build(pedestrian, (x, from, to) => new RoadSegmentTrafficDirectionAttribute
            {
                FromPosition = from,
                ToPosition = to,
                DirectionId = x.Value.Translation.Identifier,
                DirectionLabel = x.Value.Translation.Name
            }) ?? current.PedestrianTrafficDirections
        };
    }

    private static void SetStreetNames(RoadSegmentRecord segment, RoadSegmentDynamicAttributeValues<StreetNameLocalId> streetNames)
    {
        segment.DynamicAttributes = segment.DynamicAttributes with { StreetNames = BuildStreetNames(streetNames)! };
    }

    private static RoadSegmentStreetNameAttribute[]? BuildStreetNames(RoadSegmentDynamicAttributeValues<StreetNameLocalId>? streetNames)
    {
        return Build(streetNames, (x, from, to) => new RoadSegmentStreetNameAttribute
        {
            FromPosition = from,
            ToPosition = to,
            SideId = x.Side.Translation.Identifier,
            SideLabel = x.Side.Translation.Name,
            StreetNameId = x.Value.ToInt32()
        });
    }

    private static RoadSegmentTrafficDirectionAttribute[]? BuildTrafficDirections(RoadSegmentDynamicAttributeValues<RoadSegmentTrafficDirection>? directions)
    {
        return Build(directions, (x, from, to) => new RoadSegmentTrafficDirectionAttribute
        {
            FromPosition = from,
            ToPosition = to,
            DirectionId = x.Value.Translation.Identifier,
            DirectionLabel = x.Value.Translation.Name
        });
    }

    private static TAttribute[]? Build<T, TAttribute>(RoadSegmentDynamicAttributeValues<T>? values, Func<RoadSegmentDynamicAttributeValue<T>, double, double, TAttribute> build)
        where T : notnull
        where TAttribute : RoadSegmentDynamicAttribute
    {
        return values?.Values
            .Select(x => build(x, x.Coverage.From.ToDouble(), x.Coverage.To.ToDouble()))
            .ToArray();
    }

    private static void SetRoads(RoadSegmentRecord segment, IEnumerable<EuropeanRoadNumber> europeanRoads, IEnumerable<NationalRoadNumber> nationalRoads)
    {
        segment.DynamicAttributes = segment.DynamicAttributes with
        {
            EuropeanRoads = europeanRoads.Select(x => x.ToString()).Distinct().ToArray(),
            NationalRoads = nationalRoads.Select(x => x.ToString()).Distinct().ToArray()
        };
    }

    private static string[] With(IReadOnlyList<string> roads, string number) => [.. Without(roads, number), number];

    private static string[] Without(IReadOnlyList<string> roads, string number) => roads.Where(x => x != number).ToArray();
}
