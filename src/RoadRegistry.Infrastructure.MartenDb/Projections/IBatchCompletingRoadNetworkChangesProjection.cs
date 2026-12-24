namespace RoadRegistry.Infrastructure.MartenDb.Projections;

using JasperFx.Events;

// A sub-projection that derives rows from what a whole batch left behind, instead of from one event. What it derives
// depends on more than the object an event is about - whether a road node is needed depends on the roads around it -
// so there is no single event to hang it on.
//
// The driver calls it once per batch, after every handler has run and before the batch is saved: the changes of the
// batch are in the change tracker, not in the database yet. Only the events that were applied are handed over; a batch
// that applied none does not call it.
public interface IBatchCompletingRoadNetworkChangesProjection<in TSession>
{
    Task CompleteBatchAsync(TSession session, IReadOnlyList<IEvent> events, CancellationToken cancellationToken);
}
