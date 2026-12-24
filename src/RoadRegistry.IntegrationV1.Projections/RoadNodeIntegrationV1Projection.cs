namespace RoadRegistry.IntegrationV1.Projections;

using System.Threading;
using System.Threading.Tasks;
using Be.Vlaanderen.Basisregisters.GrAr.Provenance;
using JasperFx.Events;
using RoadRegistry.Extensions;
using RoadRegistry.Infrastructure.MartenDb.Projections;
using RoadRegistry.RoadNode.Events.V1;
using RoadRegistry.RoadNode.Events.V2;
using RoadRegistry.ValueObjects;
using Schema;
using Schema.Records;

public class RoadNodeIntegrationV1Projection : RunnerDbContextRoadNetworkChangesProjection<IntegrationV1Context>
{
    public RoadNodeIntegrationV1Projection()
    {
        When<IEvent<ImportedRoadNode>>((context, e, ct) =>
            Add(context, e, e.Data.RoadNodeId, e.Data.Version, e.Data.Geometry, e.Data.Type, e.Data.Provenance, ct));

        When<IEvent<RoadNodeAdded>>((context, e, ct) =>
            Add(context, e, e.Data.RoadNodeId, e.Data.Version, e.Data.Geometry, e.Data.Type, e.Data.Provenance, ct));

        When<IEvent<RoadNodeModified>>((context, e, ct) =>
            context.Update<RoadNodeRecord>(e, e.Data.RoadNodeId, e.Data.Provenance,
                record => Write(record, e.Data.Version, e.Data.Geometry, e.Data.Type), Logger, ct));

        When<IEvent<RoadNodeRemoved>>((context, e, ct) =>
            context.MarkRemoved<RoadNodeRecord>(e, e.Data.RoadNodeId, e.Data.Provenance, Logger, ct));

        // Ingewonnen, or removed along with what was.
        When<IEvent<RoadNodeWasMigrated>>((context, e, ct) =>
            context.Delete<RoadNodeRecord>(e, e.Data.RoadNodeId.ToInt32(), e.Data.Provenance, isRemoved: false, ct));

        When<IEvent<RoadNodeWasRemovedBecauseOfMigration>>((context, e, ct) =>
            context.Delete<RoadNodeRecord>(e, e.Data.RoadNodeId.ToInt32(), e.Data.Provenance, isRemoved: true, ct));

        When<IEvent<RoadNodeWasRemoved>>((context, e, ct) =>
            context.Delete<RoadNodeRecord>(e, e.Data.RoadNodeId.ToInt32(), e.Data.Provenance, isRemoved: true, ct));
    }

    private static Task Add(IntegrationV1Context context, IEvent e, int id, int version, RoadNodeGeometry geometry, string type, ProvenanceData provenance, CancellationToken ct)
    {
        return context.Upsert(e, id, () => new RoadNodeRecord { Id = id }, provenance, record => Write(record, version, geometry, type), ct);
    }

    private static void Write(RoadNodeRecord record, int version, RoadNodeGeometry geometry, string type)
    {
        var translation = RoadNodeType.Parse(type).Translation;

        record.Version = version;
        record.TypeId = translation.Identifier;
        record.TypeLabel = translation.Name;
        record.SetGeometry(geometry.EnsureLambert72().Value.Force2D());
    }
}
