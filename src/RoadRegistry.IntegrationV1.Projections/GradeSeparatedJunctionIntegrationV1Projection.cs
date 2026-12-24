namespace RoadRegistry.IntegrationV1.Projections;

using System.Threading;
using System.Threading.Tasks;
using Be.Vlaanderen.Basisregisters.GrAr.Provenance;
using JasperFx.Events;
using RoadRegistry.GradeSeparatedJunction.Events.V1;
using RoadRegistry.GradeSeparatedJunction.Events.V2;
using RoadRegistry.Infrastructure.MartenDb.Projections;
using RoadRegistry.ValueObjects;
using Schema;
using Schema.Records;

public class GradeSeparatedJunctionIntegrationV1Projection : RunnerDbContextRoadNetworkChangesProjection<IntegrationV1Context>
{
    public GradeSeparatedJunctionIntegrationV1Projection()
    {
        When<IEvent<ImportedGradeSeparatedJunction>>((context, e, ct) =>
            Add(context, e, e.Data.Id, e.Data.LowerRoadSegmentId, e.Data.UpperRoadSegmentId, e.Data.Type, e.Data.Provenance, ct));

        When<IEvent<GradeSeparatedJunctionAdded>>((context, e, ct) =>
            Add(context, e, e.Data.Id, e.Data.LowerRoadSegmentId, e.Data.UpperRoadSegmentId, e.Data.Type, e.Data.Provenance, ct));

        When<IEvent<GradeSeparatedJunctionModified>>((context, e, ct) =>
            context.Update<GradeSeparatedJunctionRecord>(e, e.Data.Id, e.Data.Provenance,
                record => Write(record, e.Data.LowerRoadSegmentId, e.Data.UpperRoadSegmentId, e.Data.Type), Logger, ct));

        // The V1 structure has no geometry for a junction.
        When<IEvent<GradeSeparatedJunctionGeometryModified>>((_, _, _) => Task.CompletedTask);

        When<IEvent<GradeSeparatedJunctionRemoved>>((context, e, ct) =>
            context.MarkRemoved<GradeSeparatedJunctionRecord>(e, e.Data.Id, e.Data.Provenance, Logger, ct));

        // Ingewonnen, or gone because a road segment it was on is.
        When<IEvent<GradeSeparatedJunctionWasMigrated>>((context, e, ct) =>
            context.Delete<GradeSeparatedJunctionRecord>(e, e.Data.GradeSeparatedJunctionId.ToInt32(), e.Data.Provenance, isRemoved: false, ct));

        When<IEvent<GradeSeparatedJunctionWasRemovedBecauseOfMigration>>((context, e, ct) =>
            context.Delete<GradeSeparatedJunctionRecord>(e, e.Data.GradeSeparatedJunctionId.ToInt32(), e.Data.Provenance, isRemoved: true, ct));

        When<IEvent<GradeSeparatedJunctionWasRemoved>>((context, e, ct) =>
            context.Delete<GradeSeparatedJunctionRecord>(e, e.Data.GradeSeparatedJunctionId.ToInt32(), e.Data.Provenance, isRemoved: true, ct));

        When<IEvent<GradeSeparatedJunctionWasChangedToGradeJunction>>((context, e, ct) =>
            context.Delete<GradeSeparatedJunctionRecord>(e, e.Data.GradeSeparatedJunctionId.ToInt32(), e.Data.Provenance, isRemoved: true, ct));
    }

    private static Task Add(IntegrationV1Context context, IEvent e, int id, int lowerRoadSegmentId, int upperRoadSegmentId, string type, ProvenanceData provenance, CancellationToken ct)
    {
        return context.Upsert(e, id, () => new GradeSeparatedJunctionRecord { Id = id }, provenance,
            record => Write(record, lowerRoadSegmentId, upperRoadSegmentId, type), ct);
    }

    private static void Write(GradeSeparatedJunctionRecord record, int lowerRoadSegmentId, int upperRoadSegmentId, string type)
    {
        var translation = GradeSeparatedJunctionType.Parse(type).Translation;

        record.LowerRoadSegmentId = lowerRoadSegmentId;
        record.UpperRoadSegmentId = upperRoadSegmentId;
        record.TypeId = translation.Identifier;
        record.TypeLabel = translation.Name;
    }
}
