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
using RoadRegistry.RoadSegment.Events.V1;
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
        // V1
        // The values are mapped to their V2 equivalent (see V1ToV2), null when there is none. V1 knows no traffic
        // directions, so a road segment that is not ingewonnen has no rows for them.
        When<IEvent<ImportedRoadSegment>>((context, e, ct) =>
            Create(context, e.Data.RoadSegmentId, e.Data.Provenance, segment =>
            {
                SetV1(segment, e.Data.Geometry, e.Data.Status, e.Data.GeometryDrawMethod, e.Data.StartNodeId, e.Data.EndNodeId,
                    e.Data.Morphology, e.Data.Category, e.Data.AccessRestriction,
                    e.Data.Surfaces.Select(x => (x.FromPosition, x.ToPosition, x.Type)),
                    e.Data.LeftSide.StreetNameId, e.Data.RightSide.StreetNameId, e.Data.MaintenanceAuthority.Code);
                SetRoads(segment,
                    e.Data.PartOfEuropeanRoads.Select(x => EuropeanRoadNumber.Parse(x.Number)),
                    e.Data.PartOfNationalRoads.Select(x => NationalRoadNumber.Parse(x.Number)),
                    e.Data.Provenance);
            }, ct));

        When<IEvent<RoadSegmentAdded>>((context, e, ct) =>
            Create(context, e.Data.RoadSegmentId, e.Data.Provenance, segment =>
            {
                SetV1(segment, e.Data.Geometry, e.Data.Status, e.Data.GeometryDrawMethod, e.Data.StartNodeId, e.Data.EndNodeId,
                    e.Data.Morphology, e.Data.Category, e.Data.AccessRestriction,
                    e.Data.Surfaces.Select(x => (x.FromPosition, x.ToPosition, x.Type)),
                    e.Data.LeftSide.StreetNameId, e.Data.RightSide.StreetNameId, e.Data.MaintenanceAuthority.Code);
                SetRoads(segment, [], [], e.Data.Provenance);
            }, ct));

        // The road numbers have events of their own.
        When<IEvent<RoadSegmentModified>>((context, e, ct) =>
            Create(context, e.Data.RoadSegmentId, e.Data.Provenance, segment =>
                SetV1(segment, e.Data.Geometry, e.Data.Status, e.Data.GeometryDrawMethod, e.Data.StartNodeId, e.Data.EndNodeId,
                    e.Data.Morphology, e.Data.Category, e.Data.AccessRestriction,
                    e.Data.Surfaces.Select(x => (x.FromPosition, x.ToPosition, x.Type)),
                    e.Data.LeftSide.StreetNameId, e.Data.RightSide.StreetNameId, e.Data.MaintenanceAuthority.Code), ct));

        When<IEvent<RoadSegmentAttributesModified>>((context, e, ct) =>
            Change(context, e.Data.RoadSegmentId, e.Data.Provenance, segment =>
            {
                var length = segment.Geometry.Length;

                if (e.Data.Status is not null)
                {
                    var method = segment.MethodId is not null
                        ? RoadSegmentGeometryDrawMethodV2.ByIdentifier.GetValueOrDefault(segment.MethodId.Value)
                        : null;
                    SetStatus(segment, V1ToV2.Status(e.Data.Status, method!));
                }
                if (e.Data.Morphology is not null)
                {
                    SetV1Morphology(segment, e.Data.Morphology, length);
                }
                if (e.Data.Category is not null)
                {
                    SetV1Category(segment, e.Data.Category, length);
                }
                if (e.Data.AccessRestriction is not null)
                {
                    SetV1AccessRestriction(segment, e.Data.AccessRestriction, length);
                }
                if (e.Data.Surfaces is not null)
                {
                    SetV1Surfaces(segment, e.Data.Surfaces.Select(x => (x.FromPosition, x.ToPosition, x.Type)), length);
                }
                if (e.Data.MaintenanceAuthority is not null)
                {
                    SetV1Maintainer(segment, e.Data.MaintenanceAuthority.Code, length);
                }
                ChangeV1StreetNames(segment, e.Data.LeftSide?.StreetNameId, e.Data.RightSide?.StreetNameId, length);
            }, ct));

        When<IEvent<RoadSegmentGeometryModified>>((context, e, ct) =>
            Change(context, e.Data.RoadSegmentId, e.Data.Provenance, segment =>
            {
                SetGeometry(segment, e.Data.Geometry);

                // Apart from the surfaces, which the event carries, every V1 value holds for the whole road segment.
                var length = segment.Geometry.Length;
                SetV1Surfaces(segment, e.Data.Surfaces.Select(x => (x.FromPosition, x.ToPosition, x.Type)), length);
                foreach (var attribute in segment.Morphologies
                             .Concat<RoadSegmentAttributeRecord>(segment.Categories)
                             .Concat(segment.AccessRestrictions)
                             .Concat(segment.StreetNames)
                             .Concat(segment.Maintainers))
                {
                    attribute.ToPosition = length;
                }
            }, ct));

        When<IEvent<RoadSegmentStreetNamesChanged>>((context, e, ct) =>
            Change(context, e.Data.RoadSegmentId, e.Data.Provenance, segment =>
                ChangeV1StreetNames(segment, e.Data.LeftSideStreetNameId, e.Data.RightSideStreetNameId, segment.Geometry.Length), ct));

        When<IEvent<RoadSegmentRemoved>>((context, e, ct) =>
            Change(context, e.Data.RoadSegmentId, e.Data.Provenance, segment => Remove(segment, e.Data.Provenance), ct));

        // Does not remove the road segment: in the old system it moved to another SqlStreamStore stream when its
        // geometry stopped being outlined, and only the outlined variant was removed.
        When<IEvent<OutlinedRoadSegmentRemoved>>((_, _, _) => Task.CompletedTask);

        When<IEvent<RoadSegmentAddedToEuropeanRoad>>((context, e, ct) =>
            Change(context, e.Data.RoadSegmentId, segment => AddRoad(segment.EuropeanRoads, EuropeanRoadNumber.Parse(e.Data.Number).ToString(), e.Data.Provenance), ct));
        When<IEvent<RoadSegmentRemovedFromEuropeanRoad>>((context, e, ct) =>
            Change(context, e.Data.RoadSegmentId, segment => RemoveRoad(segment.EuropeanRoads, EuropeanRoadNumber.Parse(e.Data.Number).ToString(), e.Data.Provenance), ct));
        When<IEvent<RoadSegmentAddedToNationalRoad>>((context, e, ct) =>
            Change(context, e.Data.RoadSegmentId, segment => AddRoad(segment.NationalRoads, NationalRoadNumber.Parse(e.Data.Number).ToString(), e.Data.Provenance), ct));
        When<IEvent<RoadSegmentRemovedFromNationalRoad>>((context, e, ct) =>
            Change(context, e.Data.RoadSegmentId, segment => RemoveRoad(segment.NationalRoads, NationalRoadNumber.Parse(e.Data.Number).ToString(), e.Data.Provenance), ct));

        // V2 has no numbered roads.
        When<IEvent<RoadSegmentAddedToNumberedRoad>>((_, _, _) => Task.CompletedTask);
        When<IEvent<RoadSegmentRemovedFromNumberedRoad>>((_, _, _) => Task.CompletedTask);

        // V2
        When<IEvent<RoadSegmentWasAdded>>((context, e, ct) =>
            Create(context, e.Data.RoadSegmentId.ToInt32(), e.Data.Provenance, segment =>
            {
                SetV2(segment, e.Data.Geometry, e.Data.Status, e.Data.GeometryDrawMethod, e.Data.StartNodeId, e.Data.EndNodeId);
                SetAttributes(segment, e.Data.Morphology, e.Data.Category, e.Data.AccessRestriction, e.Data.SurfaceType, e.Data.StreetNameId,
                    e.Data.MaintenanceAuthorityId, e.Data.CarTrafficDirection, e.Data.BikeTrafficDirection, e.Data.PedestrianTrafficDirection);
                SetRoads(segment, e.Data.EuropeanRoadNumbers, e.Data.NationalRoadNumbers, e.Data.Provenance);
            }, ct));

        When<IEvent<RoadSegmentWasMigrated>>((context, e, ct) =>
            Create(context, e.Data.RoadSegmentId.ToInt32(), e.Data.Provenance, segment =>
            {
                SetV2(segment, e.Data.Geometry, e.Data.Status, e.Data.GeometryDrawMethod, e.Data.StartNodeId, e.Data.EndNodeId);
                SetAttributes(segment, e.Data.Morphology, e.Data.Category, e.Data.AccessRestriction, e.Data.SurfaceType, e.Data.StreetNameId,
                    e.Data.MaintenanceAuthorityId, e.Data.CarTrafficDirection, e.Data.BikeTrafficDirection, e.Data.PedestrianTrafficDirection);
                SetRoads(segment, e.Data.EuropeanRoadNumbers, e.Data.NationalRoadNumbers, e.Data.Provenance);
            }, ct));

        When<IEvent<RoadSegmentWasMerged>>((context, e, ct) =>
            Create(context, e.Data.RoadSegmentId.ToInt32(), e.Data.Provenance, segment =>
            {
                SetV2(segment, e.Data.Geometry, e.Data.Status, e.Data.GeometryDrawMethod, e.Data.StartNodeId, e.Data.EndNodeId);
                SetAttributes(segment, e.Data.Morphology, e.Data.Category, e.Data.AccessRestriction, e.Data.SurfaceType, e.Data.StreetNameId,
                    e.Data.MaintenanceAuthorityId, e.Data.CarTrafficDirection, e.Data.BikeTrafficDirection, e.Data.PedestrianTrafficDirection);
                SetRoads(segment, e.Data.EuropeanRoadNumbers, e.Data.NationalRoadNumbers, e.Data.Provenance);
            }, ct));

        When<IEvent<OutlinedRoadSegmentWasAdded>>((context, e, ct) =>
            Create(context, e.Data.RoadSegmentId.ToInt32(), e.Data.Provenance, segment =>
            {
                SetV2(segment, e.Data.Geometry, e.Data.Status, RoadSegmentGeometryDrawMethodV2.Ingeschetst, null, null);
                SetAttributes(segment, e.Data.Morphology, e.Data.Category, e.Data.AccessRestriction, e.Data.SurfaceType, e.Data.StreetNameId,
                    e.Data.MaintenanceAuthorityId, e.Data.CarTrafficDirection, e.Data.BikeTrafficDirection, e.Data.PedestrianTrafficDirection);
                SetRoads(segment, [], [], e.Data.Provenance);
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
            Change(context, e.Data.RoadSegmentId.ToInt32(), e.Data.Provenance, segment => Remove(segment, e.Data.Provenance), ct));
        When<IEvent<RoadSegmentWasRemovedBecauseOfMigration>>((context, e, ct) =>
            Change(context, e.Data.RoadSegmentId.ToInt32(), e.Data.Provenance, segment =>
            {
                segment.IsV2 = true;
                Remove(segment, e.Data.Provenance);
            }, ct));

        // Nothing to do: the RoadSegmentWasMigrated that follows the correction takes the removal back.
        When<IEvent<RoadSegmentRemovalWasCorrectedBecauseOfMigration>>((_, _, _) => Task.CompletedTask);

        // Retired is not removed: the road segment stays, gehistoreerd and without road nodes.
        When<IEvent<RoadSegmentWasRetiredBecauseOfMerger>>((context, e, ct) =>
            Change(context, e.Data.RoadSegmentId.ToInt32(), e.Data.Provenance, Retire, ct));
        When<IEvent<RoadSegmentWasRetiredBecauseOfSplit>>((context, e, ct) =>
            Change(context, e.Data.RoadSegmentId.ToInt32(), e.Data.Provenance, Retire, ct));

        When<IEvent<RoadSegmentWasAddedToEuropeanRoad>>((context, e, ct) =>
            Change(context, e.Data.RoadSegmentId.ToInt32(), segment => AddRoad(segment.EuropeanRoads, e.Data.Number.ToString(), e.Data.Provenance), ct));
        When<IEvent<RoadSegmentWasRemovedFromEuropeanRoad>>((context, e, ct) =>
            Change(context, e.Data.RoadSegmentId.ToInt32(), segment => RemoveRoad(segment.EuropeanRoads, e.Data.Number.ToString(), e.Data.Provenance), ct));
        When<IEvent<RoadSegmentWasAddedToNationalRoad>>((context, e, ct) =>
            Change(context, e.Data.RoadSegmentId.ToInt32(), segment => AddRoad(segment.NationalRoads, e.Data.Number.ToString(), e.Data.Provenance), ct));
        When<IEvent<RoadSegmentWasRemovedFromNationalRoad>>((context, e, ct) =>
            Change(context, e.Data.RoadSegmentId.ToInt32(), segment => RemoveRoad(segment.NationalRoads, e.Data.Number.ToString(), e.Data.Provenance), ct));
    }

    // One set of queries for the whole batch instead of one per event.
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

        await WithEverything(context).Where(x => ids.Contains(x.Id)).LoadAsync(cancellationToken);

        _prefetchedContext.SetTarget(context);
        _prefetchedIds = [.. ids];
    }

    private static IQueryable<RoadSegmentRecord> WithEverything(IntegrationV2Context context)
    {
        return context.RoadSegments
            .Include(x => x.Morphologies)
            .Include(x => x.Categories)
            .Include(x => x.AccessRestrictions)
            .Include(x => x.Surfaces)
            .Include(x => x.StreetNames)
            .Include(x => x.Maintainers)
            .Include(x => x.TrafficDirections)
            .Include(x => x.EuropeanRoads)
            .Include(x => x.NationalRoads)
            .AsSplitQuery();
    }

    private async Task<RoadSegmentRecord?> Find(IntegrationV2Context context, int id, CancellationToken ct)
    {
        // A tracked road segment was either loaded with everything under it or added by this batch.
        var tracked = context.RoadSegments.Local.FindEntry(id)?.Entity;
        if (tracked is not null)
        {
            return tracked;
        }

        if (_prefetchedContext.TryGetTarget(out var prefetched) && ReferenceEquals(prefetched, context) && _prefetchedIds.Contains(id))
        {
            return null;
        }

        return await WithEverything(context).SingleOrDefaultAsync(x => x.Id == id, ct);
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

    private Task Change(IntegrationV2Context context, int id, ProvenanceData provenance, Action<RoadSegmentRecord> write, CancellationToken ct)
    {
        return Change(context, id, segment =>
        {
            write(segment);
            segment.SetVersion(provenance);
        }, ct);
    }

    // Without a provenance the version of the road segment is left alone: a road number has a version of its own.
    private async Task Change(IntegrationV2Context context, int id, Action<RoadSegmentRecord> write, CancellationToken ct)
    {
        var segment = await Find(context, id, ct);
        if (segment is null)
        {
            // There is nothing to apply the change to, and the event does not carry the rest of the road segment.
            Logger?.LogWarning("Road segment {RoadSegmentId} is changed but is not in the integration database.", id);
            return;
        }

        write(segment);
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
    private static void Remove(RoadSegmentRecord segment, ProvenanceData provenance)
    {
        segment.IsRemoved = true;
        SetRoads(segment, [], [], provenance);
    }

    private static void SetV2(RoadSegmentRecord segment, RoadSegmentGeometry geometry, RoadSegmentStatusV2 status, RoadSegmentGeometryDrawMethodV2 method, RoadNodeId? startNodeId, RoadNodeId? endNodeId)
    {
        segment.IsV2 = true;
        SetGeometry(segment, geometry);
        SetStatus(segment, status);
        SetMethod(segment, method);
        SetNodes(segment, startNodeId, endNodeId);
    }

    private static void SetGeometry(RoadSegmentRecord segment, RoadSegmentGeometry geometry)
    {
        segment.SetGeometry(geometry.EnsureLambert08().RoundToCm().Value.Force2D());
    }

    private static void SetStatus(RoadSegmentRecord segment, RoadSegmentStatusV2? status)
    {
        segment.StatusId = status?.Translation.Identifier;
        segment.StatusLabel = status?.Translation.Name;
    }

    private static void SetMethod(RoadSegmentRecord segment, RoadSegmentGeometryDrawMethodV2? method)
    {
        segment.MethodId = method?.Translation.Identifier;
        segment.MethodLabel = method?.Translation.Name;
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
        if (morphology is not null)
        {
            segment.Morphologies.Clear();
            segment.Morphologies.AddRange(Build(morphology, x => new RoadSegmentMorphologyRecord
            {
                MorphologyId = x.Value.Translation.Identifier,
                MorphologyLabel = x.Value.Translation.Name
            }));
        }
        if (category is not null)
        {
            segment.Categories.Clear();
            segment.Categories.AddRange(Build(category, x => new RoadSegmentCategoryRecord
            {
                CategoryId = x.Value.Translation.Identifier,
                CategoryLabel = x.Value.Translation.Name
            }));
        }
        if (accessRestriction is not null)
        {
            segment.AccessRestrictions.Clear();
            segment.AccessRestrictions.AddRange(Build(accessRestriction, x => new RoadSegmentAccessRestrictionRecord
            {
                AccessRestrictionId = x.Value.Translation.Identifier,
                AccessRestrictionLabel = x.Value.Translation.Name
            }));
        }
        if (surfaceType is not null)
        {
            segment.Surfaces.Clear();
            segment.Surfaces.AddRange(Build(surfaceType, x => new RoadSegmentSurfaceRecord
            {
                SurfaceTypeId = x.Value.Translation.Identifier,
                SurfaceTypeLabel = x.Value.Translation.Name
            }));
        }
        if (streetName is not null)
        {
            SetStreetNames(segment, streetName);
        }
        if (maintainer is not null)
        {
            segment.Maintainers.Clear();
            segment.Maintainers.AddRange(Build(maintainer, x => new RoadSegmentMaintainerRecord
            {
                SideId = x.Side.Translation.Identifier,
                SideLabel = x.Side.Translation.Name,
                MaintainerId = x.Value.ToString()
            }));
        }
        if (car is not null)
        {
            SetTrafficDirections(segment, RoadSegmentTrafficDirectionRecord.Car, car, x => (x.Translation.Identifier, x.Translation.Name));
        }
        if (bike is not null)
        {
            SetTrafficDirections(segment, RoadSegmentTrafficDirectionRecord.Bike, bike, x => (x.Translation.Identifier, x.Translation.Name));
        }
        if (pedestrian is not null)
        {
            SetTrafficDirections(segment, RoadSegmentTrafficDirectionRecord.Pedestrian, pedestrian, x => (x.Translation.Identifier, x.Translation.Name));
        }
    }

    private static void SetStreetNames(RoadSegmentRecord segment, RoadSegmentDynamicAttributeValues<StreetNameLocalId> streetNames)
    {
        segment.StreetNames.Clear();
        segment.StreetNames.AddRange(Build(streetNames, x => new RoadSegmentStreetNameRecord
        {
            SideId = x.Side.Translation.Identifier,
            SideLabel = x.Side.Translation.Name,
            StreetNameId = x.Value.ToInt32()
        }));
    }

    private static void SetTrafficDirections<T>(RoadSegmentRecord segment, string trafficType, RoadSegmentDynamicAttributeValues<T> values, Func<T, (int Id, string Label)> direction)
        where T : notnull
    {
        segment.TrafficDirections.RemoveAll(x => x.TrafficType == trafficType);
        segment.TrafficDirections.AddRange(Build(values, x =>
        {
            var (id, label) = direction(x.Value);
            return new RoadSegmentTrafficDirectionRecord { TrafficType = trafficType, DirectionId = id, DirectionLabel = label };
        }));
    }

    private static IEnumerable<TRecord> Build<T, TRecord>(RoadSegmentDynamicAttributeValues<T> values, Func<RoadSegmentDynamicAttributeValue<T>, TRecord> build)
        where T : notnull
        where TRecord : RoadSegmentAttributeRecord
    {
        return values.Values.Select(x =>
        {
            var record = build(x);
            record.FromPosition = x.Coverage.From.ToDouble();
            record.ToPosition = x.Coverage.To.ToDouble();
            return record;
        });
    }

    private static void SetRoads(RoadSegmentRecord segment, IEnumerable<EuropeanRoadNumber> europeanRoads, IEnumerable<NationalRoadNumber> nationalRoads, ProvenanceData provenance)
    {
        SetRoads(segment.EuropeanRoads, europeanRoads.Select(x => x.ToString()).ToHashSet(), provenance);
        SetRoads(segment.NationalRoads, nationalRoads.Select(x => x.ToString()).ToHashSet(), provenance);
    }

    private static void SetRoads<T>(List<T> roads, HashSet<string> numbers, ProvenanceData provenance)
        where T : RoadSegmentRoadNumberRecord, new()
    {
        foreach (var road in roads.Where(x => !numbers.Contains(x.Number)))
        {
            RemoveRoad(road, provenance);
        }
        foreach (var number in numbers)
        {
            AddRoad(roads, number, provenance);
        }
    }

    private static void AddRoad<T>(List<T> roads, string number, ProvenanceData provenance)
        where T : RoadSegmentRoadNumberRecord, new()
    {
        var road = roads.SingleOrDefault(x => x.Number == number);
        if (road is null)
        {
            road = new T { Number = number };
            road.SetCreatedOn(provenance);
            road.SetVersion(provenance);
            roads.Add(road);
        }
        else if (road.IsRemoved)
        {
            road.IsRemoved = false;
            road.SetVersion(provenance);
        }
    }

    private static void RemoveRoad<T>(List<T> roads, string number, ProvenanceData provenance)
        where T : RoadSegmentRoadNumberRecord
    {
        var road = roads.SingleOrDefault(x => x.Number == number);
        if (road is not null)
        {
            RemoveRoad(road, provenance);
        }
    }

    private static void RemoveRoad(RoadSegmentRoadNumberRecord road, ProvenanceData provenance)
    {
        if (!road.IsRemoved)
        {
            road.IsRemoved = true;
            road.SetVersion(provenance);
        }
    }

    private static void SetV1(RoadSegmentRecord segment, RoadSegmentGeometry geometry, string status, string method, int startNodeId, int endNodeId,
        string morphology, string category, string accessRestriction, IEnumerable<(double From, double To, string Type)> surfaces,
        int? leftStreetNameId, int? rightStreetNameId, string maintainer)
    {
        var v2Method = V1ToV2.Method(method);

        segment.IsV2 = false;
        SetGeometry(segment, geometry);
        SetMethod(segment, v2Method);
        SetStatus(segment, V1ToV2.Status(status, v2Method!));
        // 0 is "no road node" in V1.
        segment.StartNodeId = startNodeId > 0 ? startNodeId : null;
        segment.EndNodeId = endNodeId > 0 ? endNodeId : null;

        var length = segment.Geometry.Length;
        SetV1Morphology(segment, morphology, length);
        SetV1Category(segment, category, length);
        SetV1AccessRestriction(segment, accessRestriction, length);
        SetV1Surfaces(segment, surfaces, length);
        SetV1StreetNames(segment, leftStreetNameId, rightStreetNameId, length);
        SetV1Maintainer(segment, maintainer, length);
        segment.TrafficDirections.Clear();
    }

    private static void SetV1Morphology(RoadSegmentRecord segment, string value, double length)
    {
        var morphology = V1ToV2.Morphology(value);
        segment.Morphologies.Clear();
        segment.Morphologies.Add(new RoadSegmentMorphologyRecord
        {
            ToPosition = length,
            MorphologyId = morphology?.Translation.Identifier,
            MorphologyLabel = morphology?.Translation.Name
        });
    }

    private static void SetV1Category(RoadSegmentRecord segment, string value, double length)
    {
        var category = V1ToV2.Category(value);
        segment.Categories.Clear();
        segment.Categories.Add(new RoadSegmentCategoryRecord
        {
            ToPosition = length,
            CategoryId = category?.Translation.Identifier,
            CategoryLabel = category?.Translation.Name
        });
    }

    private static void SetV1AccessRestriction(RoadSegmentRecord segment, string value, double length)
    {
        var accessRestriction = V1ToV2.AccessRestriction(value);
        segment.AccessRestrictions.Clear();
        segment.AccessRestrictions.Add(new RoadSegmentAccessRestrictionRecord
        {
            ToPosition = length,
            AccessRestrictionId = accessRestriction?.Translation.Identifier,
            AccessRestrictionLabel = accessRestriction?.Translation.Name
        });
    }

    // The last surface runs to the end of the geometry as it is stored, whose length differs slightly from the V1 one.
    private static void SetV1Surfaces(RoadSegmentRecord segment, IEnumerable<(double From, double To, string Type)> values, double length)
    {
        segment.Surfaces.Clear();
        foreach (var (from, to, type) in values.OrderBy(x => x.From))
        {
            var surfaceType = V1ToV2.SurfaceType(type);
            segment.Surfaces.Add(new RoadSegmentSurfaceRecord
            {
                FromPosition = from,
                ToPosition = to,
                SurfaceTypeId = surfaceType?.Translation.Identifier,
                SurfaceTypeLabel = surfaceType?.Translation.Name
            });
        }
        if (segment.Surfaces.Count > 0)
        {
            segment.Surfaces[^1].ToPosition = length;
        }
    }

    private static void SetV1Maintainer(RoadSegmentRecord segment, string code, double length)
    {
        segment.Maintainers.Clear();
        segment.Maintainers.Add(new RoadSegmentMaintainerRecord
        {
            ToPosition = length,
            SideId = RoadSegmentAttributeSide.Beide.Translation.Identifier,
            SideLabel = RoadSegmentAttributeSide.Beide.Translation.Name,
            MaintainerId = code
        });
    }

    private static void SetV1StreetNames(RoadSegmentRecord segment, int? left, int? right, double length)
    {
        var leftId = left ?? StreetNameLocalId.NotApplicable.ToInt32();
        var rightId = right ?? StreetNameLocalId.NotApplicable.ToInt32();

        segment.StreetNames.Clear();
        if (leftId == rightId)
        {
            Add(RoadSegmentAttributeSide.Beide, leftId);
        }
        else
        {
            Add(RoadSegmentAttributeSide.Links, leftId);
            Add(RoadSegmentAttributeSide.Rechts, rightId);
        }

        void Add(RoadSegmentAttributeSide side, int streetNameId)
        {
            segment.StreetNames.Add(new RoadSegmentStreetNameRecord
            {
                ToPosition = length,
                SideId = side.Translation.Identifier,
                SideLabel = side.Translation.Name,
                StreetNameId = streetNameId
            });
        }
    }

    // Null is a side that does not change.
    private static void ChangeV1StreetNames(RoadSegmentRecord segment, int? left, int? right, double length)
    {
        if (left is null && right is null)
        {
            return;
        }

        SetV1StreetNames(segment, left ?? Current(RoadSegmentAttributeSide.Links), right ?? Current(RoadSegmentAttributeSide.Rechts), length);

        int? Current(RoadSegmentAttributeSide side)
        {
            return segment.StreetNames
                .FirstOrDefault(x => x.SideId == side.Translation.Identifier || x.SideId == RoadSegmentAttributeSide.Beide.Translation.Identifier)
                ?.StreetNameId;
        }
    }
}
