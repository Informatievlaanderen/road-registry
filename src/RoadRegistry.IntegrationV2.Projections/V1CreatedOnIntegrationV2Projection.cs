namespace RoadRegistry.IntegrationV2.Projections;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using JasperFx.Events;
using Microsoft.EntityFrameworkCore;
using NodaTime;
using RoadRegistry.GradeSeparatedJunction.Events.V1;
using RoadRegistry.GradeSeparatedJunction.Events.V2;
using RoadRegistry.Infrastructure.MartenDb.Projections;
using RoadRegistry.RoadNode.Events.V1;
using RoadRegistry.RoadNode.Events.V2;
using RoadRegistry.RoadSegment.Events.V1;
using RoadRegistry.RoadSegment.Events.V2;
using Schema;
using Schema.Records;

// Remembers when the objects of V1 were created, for the projections that start a row when one is ingewonnen. The only
// thing V2 takes from the V1 events; it does not read the V1 tables, which another projection fills at its own pace.
public class V1CreatedOnIntegrationV2Projection : RunnerDbContextRoadNetworkChangesProjection<IntegrationV2Context>,
    IBatchPrefetchingRoadNetworkChangesProjection<IntegrationV2Context>
{
    // Which objects this batch looked up, and in which context. Weak, because this projection outlives the context.
    private readonly WeakReference<IntegrationV2Context> _prefetchedContext = new(null!);
    private HashSet<(string ObjectType, int Id)> _prefetched = [];

    public V1CreatedOnIntegrationV2Projection()
    {
        When<IEvent<ImportedRoadNode>>((context, e, ct) => Remember(context, e, e.Data.Provenance.Timestamp, ct));
        When<IEvent<RoadNodeAdded>>((context, e, ct) => Remember(context, e, e.Data.Provenance.Timestamp, ct));

        // The provenance of an imported road segment is that of its last change before the import.
        When<IEvent<ImportedRoadSegment>>((context, e, ct) => Remember(context, e, Instant.FromDateTimeOffset(new DateTimeOffset(e.Data.RecordingDate)), ct));
        When<IEvent<RoadSegmentAdded>>((context, e, ct) => Remember(context, e, e.Data.Provenance.Timestamp, ct));

        When<IEvent<ImportedGradeSeparatedJunction>>((context, e, ct) => Remember(context, e, e.Data.Provenance.Timestamp, ct));
        When<IEvent<GradeSeparatedJunctionAdded>>((context, e, ct) => Remember(context, e, e.Data.Provenance.Timestamp, ct));
    }

    // Also for the objects that are ingewonnen in this batch, so the projections that ask for them find them tracked.
    public async Task PrefetchBatchAsync(IntegrationV2Context context, IReadOnlyList<IEvent> events, CancellationToken cancellationToken)
    {
        // Dropped first: a prefetch that fails halfway must not leave behind a claim that the rows are loaded.
        _prefetchedContext.SetTarget(null!);
        _prefetched = [];

        var keys = events
            .Select(KeyOf)
            .Where(key => key is not null)
            .Select(key => key!.Value)
            .ToHashSet();
        foreach (var keysOfType in keys.GroupBy(key => key.ObjectType))
        {
            var objectType = keysOfType.Key;
            var ids = keysOfType.Select(key => key.Id).ToArray();
            await context.V1CreatedOn.Where(x => x.ObjectType == objectType && ids.Contains(x.Id)).LoadAsync(cancellationToken);
        }

        _prefetchedContext.SetTarget(context);
        _prefetched = keys;
    }

    // Of an object that is created again, as a replay does, the last one counts.
    private async Task Remember(IntegrationV2Context context, IEvent e, Instant createdOn, CancellationToken ct)
    {
        var key = KeyOf(e)!.Value;
        var record = await Find(context, key, ct);
        if (record is null)
        {
            record = new V1CreatedOnRecord { ObjectType = key.ObjectType, Id = key.Id };
            context.V1CreatedOn.Add(record);
        }

        record.CreatedOnTimestamp = createdOn.ToDateTimeOffset();
    }

    private async Task<V1CreatedOnRecord?> Find(IntegrationV2Context context, (string ObjectType, int Id) key, CancellationToken ct)
    {
        var isPrefetched = _prefetchedContext.TryGetTarget(out var prefetched) && ReferenceEquals(prefetched, context) && _prefetched.Contains(key);
        return isPrefetched
            ? context.V1CreatedOn.Local.FindEntryUntyped([key.ObjectType, key.Id])?.Entity
            : await context.V1CreatedOn.FindAsync([key.ObjectType, key.Id], ct);
    }

    private static (string ObjectType, int Id)? KeyOf(IEvent e)
    {
        return e.Data switch
        {
            ImportedRoadNode x => (V1CreatedOnRecord.RoadNode, x.RoadNodeId),
            RoadNodeAdded x => (V1CreatedOnRecord.RoadNode, x.RoadNodeId),
            RoadNodeWasMigrated x => (V1CreatedOnRecord.RoadNode, x.RoadNodeId.ToInt32()),
            ImportedRoadSegment x => (V1CreatedOnRecord.RoadSegment, x.RoadSegmentId),
            RoadSegmentAdded x => (V1CreatedOnRecord.RoadSegment, x.RoadSegmentId),
            RoadSegmentWasMigrated x => (V1CreatedOnRecord.RoadSegment, x.RoadSegmentId.ToInt32()),
            ImportedGradeSeparatedJunction x => (V1CreatedOnRecord.GradeSeparatedJunction, x.Id),
            GradeSeparatedJunctionAdded x => (V1CreatedOnRecord.GradeSeparatedJunction, x.Id),
            GradeSeparatedJunctionWasMigrated x => (V1CreatedOnRecord.GradeSeparatedJunction, x.GradeSeparatedJunctionId.ToInt32()),
            _ => null
        };
    }
}
