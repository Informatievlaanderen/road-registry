namespace RoadRegistry.IntegrationV2.Projections;

using System.Threading;
using System.Threading.Tasks;
using Be.Vlaanderen.Basisregisters.GrAr.Provenance;
using JasperFx.Events;
using RoadRegistry.Extensions;
using RoadRegistry.GradeSeparatedJunction.Events.V1;
using RoadRegistry.GradeSeparatedJunction.Events.V2;
using RoadRegistry.Infrastructure.MartenDb.Projections;
using RoadRegistry.ValueObjects;
using Schema;
using Schema.Records;

public class GradeSeparatedJunctionIntegrationV2Projection : RunnerDbContextRoadNetworkChangesProjection<IntegrationV2Context>
{
    public GradeSeparatedJunctionIntegrationV2Projection()
    {
        // V1
        When<IEvent<ImportedGradeSeparatedJunction>>((context, e, ct) =>
            Write(context, e.Data.Id, false, e.Data.LowerRoadSegmentId, e.Data.UpperRoadSegmentId,
                V1ToV2.GradeSeparatedJunctionType(e.Data.Type), e.Data.Geometry, e.Data.Provenance, ct));

        When<IEvent<GradeSeparatedJunctionAdded>>((context, e, ct) =>
            Write(context, e.Data.Id, false, e.Data.LowerRoadSegmentId, e.Data.UpperRoadSegmentId,
                V1ToV2.GradeSeparatedJunctionType(e.Data.Type), e.Data.Geometry, e.Data.Provenance, ct));

        When<IEvent<GradeSeparatedJunctionModified>>((context, e, ct) =>
            Write(context, e.Data.Id, false, e.Data.LowerRoadSegmentId, e.Data.UpperRoadSegmentId,
                V1ToV2.GradeSeparatedJunctionType(e.Data.Type), e.Data.Geometry, e.Data.Provenance, ct));

        When<IEvent<GradeSeparatedJunctionGeometryModified>>((context, e, ct) =>
            context.GradeSeparatedJunctions.Update(e.Data.Id, e.Data.Provenance, record => SetGeometry(record, e.Data.Geometry), ct));

        When<IEvent<GradeSeparatedJunctionRemoved>>((context, e, ct) =>
            context.GradeSeparatedJunctions.MarkRemoved(e.Data.Id, e.Data.Provenance, ct));

        // V2
        When<IEvent<GradeSeparatedJunctionWasAdded>>((context, e, ct) =>
            Write(context, e.Data.GradeSeparatedJunctionId.ToInt32(), true, e.Data.LowerRoadSegmentId.ToInt32(), e.Data.UpperRoadSegmentId.ToInt32(),
                e.Data.Type, e.Data.Geometry, e.Data.Provenance, ct));

        // The crossing the named grade junction used to record.
        When<IEvent<GradeSeparatedJunctionWasAddedBecauseOfGradeJunctionChange>>((context, e, ct) =>
            Write(context, e.Data.GradeSeparatedJunctionId.ToInt32(), true, e.Data.LowerRoadSegmentId.ToInt32(), e.Data.UpperRoadSegmentId.ToInt32(),
                e.Data.Type, e.Data.Geometry, e.Data.Provenance, ct));

        // Neither of these two carries a geometry: that arrives in a GradeSeparatedJunctionGeometryWasChanged.
        When<IEvent<GradeSeparatedJunctionWasChanged>>((context, e, ct) =>
            context.GradeSeparatedJunctions.Update(e.Data.GradeSeparatedJunctionId.ToInt32(), e.Data.Provenance, record =>
            {
                record.LowerRoadSegmentId = e.Data.LowerRoadSegmentId?.ToInt32() ?? record.LowerRoadSegmentId;
                record.UpperRoadSegmentId = e.Data.UpperRoadSegmentId?.ToInt32() ?? record.UpperRoadSegmentId;
                if (e.Data.Type is not null)
                {
                    SetType(record, e.Data.Type);
                }
            }, ct));

        When<IEvent<GradeSeparatedJunctionWasMigrated>>((context, e, ct) =>
            context.GradeSeparatedJunctions.Update(e.Data.GradeSeparatedJunctionId.ToInt32(), e.Data.Provenance, record =>
            {
                record.IsV2 = true;
                record.LowerRoadSegmentId = e.Data.LowerRoadSegmentId.ToInt32();
                record.UpperRoadSegmentId = e.Data.UpperRoadSegmentId.ToInt32();
                SetType(record, e.Data.Type);
            }, ct));

        When<IEvent<GradeSeparatedJunctionGeometryWasChanged>>((context, e, ct) =>
            context.GradeSeparatedJunctions.Update(e.Data.GradeSeparatedJunctionId.ToInt32(), e.Data.Provenance, record => SetGeometry(record, e.Data.Geometry), ct));

        When<IEvent<GradeSeparatedJunctionWasRemoved>>((context, e, ct) =>
            context.GradeSeparatedJunctions.MarkRemoved(e.Data.GradeSeparatedJunctionId.ToInt32(), e.Data.Provenance, ct));

        // From here on the crossing is a grade junction, with a row in that table.
        When<IEvent<GradeSeparatedJunctionWasChangedToGradeJunction>>((context, e, ct) =>
            context.GradeSeparatedJunctions.MarkRemoved(e.Data.GradeSeparatedJunctionId.ToInt32(), e.Data.Provenance, ct));

        When<IEvent<GradeSeparatedJunctionWasRemovedBecauseOfMigration>>((context, e, ct) =>
            context.GradeSeparatedJunctions.Update(e.Data.GradeSeparatedJunctionId.ToInt32(), e.Data.Provenance, record =>
            {
                record.IsV2 = true;
                record.IsRemoved = true;
            }, ct));
    }

    private static Task Write(IntegrationV2Context context, int id, bool isV2, int lowerRoadSegmentId, int upperRoadSegmentId,
        GradeSeparatedJunctionTypeV2? type, JunctionGeometry? geometry, ProvenanceData provenance, CancellationToken ct)
    {
        return context.GradeSeparatedJunctions.Upsert(id, () => new GradeSeparatedJunctionRecord { Id = id }, provenance, record =>
        {
            record.IsV2 = isV2;
            record.LowerRoadSegmentId = lowerRoadSegmentId;
            record.UpperRoadSegmentId = upperRoadSegmentId;
            SetType(record, type);
            SetGeometry(record, geometry);
        }, ct);
    }

    private static void SetType(GradeSeparatedJunctionRecord record, GradeSeparatedJunctionTypeV2? type)
    {
        record.TypeId = type?.Translation.Identifier;
        record.TypeLabel = type?.Translation.Name;
    }

    private static void SetGeometry(GradeSeparatedJunctionRecord record, JunctionGeometry? geometry)
    {
        record.Geometry = geometry?.EnsureLambert08().Value.Force2D();
    }
}
