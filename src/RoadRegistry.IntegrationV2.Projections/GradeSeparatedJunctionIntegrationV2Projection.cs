namespace RoadRegistry.IntegrationV2.Projections;

using System.Threading;
using System.Threading.Tasks;
using Be.Vlaanderen.Basisregisters.GrAr.Provenance;
using JasperFx.Events;
using RoadRegistry.Extensions;
using RoadRegistry.GradeSeparatedJunction.Events.V2;
using RoadRegistry.Infrastructure.MartenDb.Projections;
using RoadRegistry.ValueObjects;
using Schema;
using Schema.Records;

public class GradeSeparatedJunctionIntegrationV2Projection : RunnerDbContextRoadNetworkChangesProjection<IntegrationV2Context>
{
    public GradeSeparatedJunctionIntegrationV2Projection()
    {
        When<IEvent<GradeSeparatedJunctionWasAdded>>((context, e, ct) =>
            Write(context, e, e.Data.GradeSeparatedJunctionId.ToInt32(), e.Data.LowerRoadSegmentId.ToInt32(), e.Data.UpperRoadSegmentId.ToInt32(),
                e.Data.Type, e.Data.Geometry, e.Data.Provenance, ct));

        // The crossing the named grade junction used to record.
        When<IEvent<GradeSeparatedJunctionWasAddedBecauseOfGradeJunctionChange>>((context, e, ct) =>
            Write(context, e, e.Data.GradeSeparatedJunctionId.ToInt32(), e.Data.LowerRoadSegmentId.ToInt32(), e.Data.UpperRoadSegmentId.ToInt32(),
                e.Data.Type, e.Data.Geometry, e.Data.Provenance, ct));

        // A junction that is still V1 has no row here until its GradeSeparatedJunctionWasMigrated, and the domain does not
        // wait for that one: a road segment that changes moves, changes or removes the junctions on it, migrated or not.
        // Those events find no row and are skipped; the migration writes the junction as it is by then.
        //
        // Neither of these two carries a geometry: that arrives in a GradeSeparatedJunctionGeometryWasChanged.
        When<IEvent<GradeSeparatedJunctionWasChanged>>((context, e, ct) =>
            context.Update<GradeSeparatedJunctionRecord>(e, e.Data.GradeSeparatedJunctionId.ToInt32(), e.Data.Provenance, record =>
            {
                record.LowerRoadSegmentId = e.Data.LowerRoadSegmentId?.ToInt32() ?? record.LowerRoadSegmentId;
                record.UpperRoadSegmentId = e.Data.UpperRoadSegmentId?.ToInt32() ?? record.UpperRoadSegmentId;
                if (e.Data.Type is not null)
                {
                    SetType(record, e.Data.Type);
                }
            }, ct, allowMissing: true));

        // Where the junction starts here. The geometry follows in a GradeSeparatedJunctionGeometryWasChanged.
        When<IEvent<GradeSeparatedJunctionWasMigrated>>(async (context, e, ct) =>
        {
            var id = e.Data.GradeSeparatedJunctionId.ToInt32();
            var createdOn = await context.FindV1CreatedOn(V1CreatedOnRecord.GradeSeparatedJunction, id, ct);
            await context.Upsert(e, id, () => new GradeSeparatedJunctionRecord { Id = id }, e.Data.Provenance, record =>
            {
                record.LowerRoadSegmentId = e.Data.LowerRoadSegmentId.ToInt32();
                record.UpperRoadSegmentId = e.Data.UpperRoadSegmentId.ToInt32();
                SetType(record, e.Data.Type);
            }, ct, createdOn);
        });

        When<IEvent<GradeSeparatedJunctionGeometryWasChanged>>((context, e, ct) =>
            context.Update<GradeSeparatedJunctionRecord>(e, e.Data.GradeSeparatedJunctionId.ToInt32(), e.Data.Provenance, record => SetGeometry(record, e.Data.Geometry), ct, allowMissing: true));

        When<IEvent<GradeSeparatedJunctionWasRemoved>>((context, e, ct) =>
            context.MarkRemoved<GradeSeparatedJunctionRecord>(e, e.Data.GradeSeparatedJunctionId.ToInt32(), e.Data.Provenance, ct, allowMissing: true));

        // From here on the crossing is a grade junction, with a row in that table.
        When<IEvent<GradeSeparatedJunctionWasChangedToGradeJunction>>((context, e, ct) =>
            context.MarkRemoved<GradeSeparatedJunctionRecord>(e, e.Data.GradeSeparatedJunctionId.ToInt32(), e.Data.Provenance, ct, allowMissing: true));

        // A junction that was not ingewonnen before has no row here to flag.
        When<IEvent<GradeSeparatedJunctionWasRemovedBecauseOfMigration>>((context, e, ct) =>
            context.MarkRemoved<GradeSeparatedJunctionRecord>(e, e.Data.GradeSeparatedJunctionId.ToInt32(), e.Data.Provenance, ct, allowMissing: true));
    }

    private static Task Write(IntegrationV2Context context, IEvent e, int id, int lowerRoadSegmentId, int upperRoadSegmentId,
        GradeSeparatedJunctionTypeV2 type, JunctionGeometry geometry, ProvenanceData provenance, CancellationToken ct)
    {
        return context.Upsert(e, id, () => new GradeSeparatedJunctionRecord { Id = id }, provenance, record =>
        {
            record.LowerRoadSegmentId = lowerRoadSegmentId;
            record.UpperRoadSegmentId = upperRoadSegmentId;
            SetType(record, type);
            SetGeometry(record, geometry);
        }, ct);
    }

    private static void SetType(GradeSeparatedJunctionRecord record, GradeSeparatedJunctionTypeV2 type)
    {
        record.TypeId = type.Translation.Identifier;
        record.TypeLabel = type.Translation.Name;
    }

    private static void SetGeometry(GradeSeparatedJunctionRecord record, JunctionGeometry geometry)
    {
        record.Geometry = geometry.EnsureLambert08().Value.Force2D();
    }
}
