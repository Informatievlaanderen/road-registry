namespace RoadRegistry.Projections.Tests.Projections.IntegrationV2;

using System;
using System.Linq;
using RoadRegistry.Infrastructure.MartenDb.Projections;
using RoadRegistry.IntegrationV2.Schema;
using RoadRegistry.Projections.Tests.Projections.WmsWfsV2;

internal static class IntegrationV2ProjectionEventCoverage
{
    // Each projection owns the events of one entity, so a new event of that entity fails its test until it is handled.
    public static void AssertHandlesEverythingIn(string eventsNamespace, RunnerDbContextRoadNetworkChangesProjection<IntegrationV2Context> projection)
    {
        var eventsOfOtherEntities = typeof(IMartenEvent).Assembly
            .GetTypes()
            .Where(x => typeof(IMartenEvent).IsAssignableFrom(x) && !x.Namespace!.StartsWith(eventsNamespace + ".", StringComparison.Ordinal))
            .ToArray();

        WmsWfsV2ProjectionEventCoverage.AssertHandledExactlyOnce(projection, eventsOfOtherEntities);
    }
}
