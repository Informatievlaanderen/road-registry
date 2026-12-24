namespace RoadRegistry.IntegrationV2.Projections;

using System.Threading.Tasks;
using JasperFx.Events;
using NetTopologySuite.Geometries;
using RoadRegistry.Extensions;
using RoadRegistry.Infrastructure.MartenDb.Projections;
using RoadRegistry.RoadNode.Events.V2;
using RoadRegistry.ValueObjects;
using Schema;
using Schema.Records;

public class RoadNodeIntegrationV2Projection : RunnerDbContextRoadNetworkChangesProjection<IntegrationV2Context>
{
    public RoadNodeIntegrationV2Projection()
    {
        When<IEvent<RoadNodeWasAdded>>((context, e, ct) =>
        {
            var id = e.Data.RoadNodeId.ToInt32();
            return context.Upsert(e, id, () => new RoadNodeRecord { Id = id }, e.Data.Provenance, record =>
            {
                record.Grensknoop = e.Data.Grensknoop;
                record.SetGeometry(ToGeometry(e.Data.Geometry));
                // Not always known yet: it then follows in a RoadNodeTypeWasChanged.
                if (e.Data.Type is not null)
                {
                    SetType(record, e.Data.Type);
                }
            }, ct);
        });

        // Carries no type: a change of it arrives in a RoadNodeTypeWasChanged.
        When<IEvent<RoadNodeWasMigrated>>(async (context, e, ct) =>
        {
            var id = e.Data.RoadNodeId.ToInt32();
            var createdOn = await context.FindV1CreatedOn(V1CreatedOnRecord.RoadNode, id, ct);
            await context.Upsert(e, id, () => new RoadNodeRecord { Id = id }, e.Data.Provenance, record =>
            {
                record.Grensknoop = e.Data.Grensknoop;
                record.SetGeometry(ToGeometry(e.Data.Geometry));
            }, ct, createdOn);
        });

        When<IEvent<RoadNodeTypeWasChanged>>((context, e, ct) =>
            context.Update<RoadNodeRecord>(e, e.Data.RoadNodeId.ToInt32(), e.Data.Provenance, record => SetType(record, e.Data.Type), ct));

        When<IEvent<RoadNodeWasChanged>>((context, e, ct) =>
            context.Update<RoadNodeRecord>(e, e.Data.RoadNodeId.ToInt32(), e.Data.Provenance, record =>
            {
                if (e.Data.Geometry is not null)
                {
                    record.SetGeometry(ToGeometry(e.Data.Geometry));
                }
                record.Grensknoop = e.Data.Grensknoop ?? record.Grensknoop;
            }, ct));

        When<IEvent<RoadNodeWasRemoved>>((context, e, ct) =>
            context.MarkRemoved<RoadNodeRecord>(e, e.Data.RoadNodeId.ToInt32(), e.Data.Provenance, ct));

        // A road node that was not ingewonnen before has no row here to flag.
        When<IEvent<RoadNodeWasRemovedBecauseOfMigration>>((context, e, ct) =>
            context.MarkRemoved<RoadNodeRecord>(e, e.Data.RoadNodeId.ToInt32(), e.Data.Provenance, ct, allowMissing: true));

        // Nothing to do: the RoadNodeWasMigrated that follows the correction takes the removal back.
        When<IEvent<RoadNodeRemovalWasCorrectedBecauseOfMigration>>((_, _, _) => Task.CompletedTask);
    }

    private static void SetType(RoadNodeRecord record, RoadNodeTypeV2 type)
    {
        record.TypeId = type.Translation.Identifier;
        record.TypeLabel = type.Translation.Name;
    }

    private static Geometry ToGeometry(RoadNodeGeometry geometry)
    {
        return geometry.EnsureLambert08().RoundToCm().Value.Force2D();
    }
}
