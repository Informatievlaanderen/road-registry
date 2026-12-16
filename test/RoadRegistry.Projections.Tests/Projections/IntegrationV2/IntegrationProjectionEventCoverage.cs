namespace RoadRegistry.Projections.Tests.Projections.IntegrationV2;

using System.Linq;
using Be.Vlaanderen.Basisregisters.ProjectionHandling.Runner;
using RoadRegistry.Infrastructure.MartenDb.Projections;
using RoadRegistry.Projections.Tests.Projections.WmsWfsV2;

internal static class IntegrationProjectionEventCoverage
{
    // Each projection owns the V1 or the V2 events of one entity, so a new one of those fails its test until it is handled.
    public static void AssertHandlesEverythingIn<TContext>(string eventsNamespace, RunnerDbContextRoadNetworkChangesProjection<TContext> projection)
        where TContext : RunnerDbContext<TContext>
    {
        var otherEvents = typeof(IMartenEvent).Assembly
            .GetTypes()
            .Where(x => typeof(IMartenEvent).IsAssignableFrom(x) && x.Namespace != eventsNamespace)
            .ToArray();

        WmsWfsV2ProjectionEventCoverage.AssertHandledExactlyOnce(projection, otherEvents);
    }
}
