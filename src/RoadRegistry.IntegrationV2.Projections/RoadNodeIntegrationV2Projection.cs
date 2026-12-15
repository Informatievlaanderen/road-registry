namespace RoadRegistry.IntegrationV2.Projections;

using System.Threading;
using System.Threading.Tasks;
using Be.Vlaanderen.Basisregisters.GrAr.Provenance;
using JasperFx.Events;
using NetTopologySuite.Geometries;
using RoadRegistry.Extensions;
using RoadRegistry.Infrastructure.MartenDb.Projections;
using RoadRegistry.RoadNode.Events.V1;
using RoadRegistry.RoadNode.Events.V2;
using RoadRegistry.ValueObjects;
using Schema;
using Schema.Records;

public class RoadNodeIntegrationV2Projection : RunnerDbContextRoadNetworkChangesProjection<IntegrationV2Context>
{
    public RoadNodeIntegrationV2Projection()
    {
        // V1
        When<IEvent<ImportedRoadNode>>((context, e, ct) =>
            WriteV1(context, e.Data.RoadNodeId, e.Data.Geometry, e.Data.Type, e.Data.Provenance, ct));

        When<IEvent<RoadNodeAdded>>((context, e, ct) =>
            WriteV1(context, e.Data.RoadNodeId, e.Data.Geometry, e.Data.Type, e.Data.Provenance, ct));

        When<IEvent<RoadNodeModified>>((context, e, ct) =>
            WriteV1(context, e.Data.RoadNodeId, e.Data.Geometry, e.Data.Type, e.Data.Provenance, ct));

        When<IEvent<RoadNodeRemoved>>((context, e, ct) =>
            context.RoadNodes.MarkRemoved(e.Data.RoadNodeId, e.Data.Provenance, ct));

        // V2
        When<IEvent<RoadNodeWasAdded>>((context, e, ct) =>
        {
            var id = e.Data.RoadNodeId.ToInt32();
            return context.RoadNodes.Upsert(id, () => new RoadNodeRecord { Id = id }, e.Data.Provenance, record =>
            {
                record.IsV2 = true;
                record.Grensknoop = e.Data.Grensknoop;
                record.SetGeometry(ToGeometry(e.Data.Geometry));
                SetType(record, e.Data.Type);
            }, ct);
        });

        // Carries no type: a change of it arrives in a RoadNodeTypeWasChanged.
        When<IEvent<RoadNodeWasMigrated>>((context, e, ct) =>
        {
            var id = e.Data.RoadNodeId.ToInt32();
            return context.RoadNodes.Upsert(id, () => new RoadNodeRecord { Id = id }, e.Data.Provenance, record =>
            {
                record.IsV2 = true;
                record.Grensknoop = e.Data.Grensknoop;
                record.SetGeometry(ToGeometry(e.Data.Geometry));
            }, ct);
        });

        When<IEvent<RoadNodeTypeWasChanged>>((context, e, ct) =>
            context.RoadNodes.Update(e.Data.RoadNodeId.ToInt32(), e.Data.Provenance, record => SetType(record, e.Data.Type), ct));

        When<IEvent<RoadNodeWasChanged>>((context, e, ct) =>
            context.RoadNodes.Update(e.Data.RoadNodeId.ToInt32(), e.Data.Provenance, record =>
            {
                if (e.Data.Geometry is not null)
                {
                    record.SetGeometry(ToGeometry(e.Data.Geometry));
                }
                record.Grensknoop = e.Data.Grensknoop ?? record.Grensknoop;
            }, ct));

        When<IEvent<RoadNodeWasRemoved>>((context, e, ct) =>
            context.RoadNodes.MarkRemoved(e.Data.RoadNodeId.ToInt32(), e.Data.Provenance, ct));

        When<IEvent<RoadNodeWasRemovedBecauseOfMigration>>((context, e, ct) =>
            context.RoadNodes.Update(e.Data.RoadNodeId.ToInt32(), e.Data.Provenance, record =>
            {
                record.IsV2 = true;
                record.IsRemoved = true;
            }, ct));

        // Nothing to do: the RoadNodeWasMigrated that follows the correction takes the removal back.
        When<IEvent<RoadNodeRemovalWasCorrectedBecauseOfMigration>>((_, _, _) => Task.CompletedTask);
    }

    private static Task WriteV1(IntegrationV2Context context, int id, RoadNodeGeometry geometry, string type, ProvenanceData provenance, CancellationToken ct)
    {
        return context.RoadNodes.Upsert(id, () => new RoadNodeRecord { Id = id }, provenance, record =>
        {
            record.IsV2 = false;
            record.Grensknoop = null;
            record.SetGeometry(ToGeometry(geometry));
            SetType(record, V1ToV2.RoadNodeType(type));
        }, ct);
    }

    private static void SetType(RoadNodeRecord record, RoadNodeTypeV2? type)
    {
        record.TypeId = type?.Translation.Identifier;
        record.TypeLabel = type?.Translation.Name;
    }

    private static Geometry ToGeometry(RoadNodeGeometry geometry)
    {
        return geometry.EnsureLambert08().RoundToCm().Value.Force2D();
    }
}
