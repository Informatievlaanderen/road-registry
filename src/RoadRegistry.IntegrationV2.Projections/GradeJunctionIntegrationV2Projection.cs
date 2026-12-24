namespace RoadRegistry.IntegrationV2.Projections;

using System.Threading;
using System.Threading.Tasks;
using Be.Vlaanderen.Basisregisters.GrAr.Provenance;
using JasperFx.Events;
using RoadRegistry.Extensions;
using RoadRegistry.GradeJunction.Events.V2;
using RoadRegistry.Infrastructure.MartenDb.Projections;
using RoadRegistry.ValueObjects;
using Schema;
using Schema.Records;

public class GradeJunctionIntegrationV2Projection : RunnerDbContextRoadNetworkChangesProjection<IntegrationV2Context>
{
    public GradeJunctionIntegrationV2Projection()
    {
        When<IEvent<GradeJunctionWasAdded>>((context, e, ct) =>
            Write(context, e, e.Data.GradeJunctionId, e.Data.RoadSegmentId1, e.Data.RoadSegmentId2, e.Data.Geometry, e.Data.Provenance, ct));

        // The crossing the named grade separated junction used to record.
        When<IEvent<GradeJunctionWasAddedBecauseOfGradeSeparatedJunctionChange>>((context, e, ct) =>
            Write(context, e, e.Data.GradeJunctionId, e.Data.RoadSegmentId1, e.Data.RoadSegmentId2, e.Data.Geometry, e.Data.Provenance, ct));

        When<IEvent<GradeJunctionWasChanged>>((context, e, ct) =>
            context.Update<GradeJunctionRecord>(e, e.Data.GradeJunctionId.ToInt32(), e.Data.Provenance, record =>
            {
                record.RoadSegmentId1 = e.Data.RoadSegmentId1?.ToInt32() ?? record.RoadSegmentId1;
                record.RoadSegmentId2 = e.Data.RoadSegmentId2?.ToInt32() ?? record.RoadSegmentId2;
            }, ct));

        When<IEvent<GradeJunctionGeometryWasChanged>>((context, e, ct) =>
            context.Update<GradeJunctionRecord>(e, e.Data.GradeJunctionId.ToInt32(), e.Data.Provenance,
                record => record.Geometry = e.Data.Geometry.EnsureLambert08().Value.Force2D(), ct));

        When<IEvent<GradeJunctionWasRemoved>>((context, e, ct) =>
            context.MarkRemoved<GradeJunctionRecord>(e, e.Data.GradeJunctionId.ToInt32(), e.Data.Provenance, ct));

        // From here on the crossing is a grade separated junction, with a row in that table.
        When<IEvent<GradeJunctionWasChangedToGradeSeparatedJunction>>((context, e, ct) =>
            context.MarkRemoved<GradeJunctionRecord>(e, e.Data.GradeJunctionId.ToInt32(), e.Data.Provenance, ct));
    }

    private static Task Write(IntegrationV2Context context, IEvent e, GradeJunctionId gradeJunctionId, RoadSegmentId roadSegmentId1, RoadSegmentId roadSegmentId2, JunctionGeometry geometry, ProvenanceData provenance, CancellationToken ct)
    {
        var id = gradeJunctionId.ToInt32();
        return context.Upsert(e, id, () => new GradeJunctionRecord { Id = id }, provenance, record =>
        {
            record.RoadSegmentId1 = roadSegmentId1.ToInt32();
            record.RoadSegmentId2 = roadSegmentId2.ToInt32();
            record.Geometry = geometry.EnsureLambert08().Value.Force2D();
        }, ct);
    }
}
