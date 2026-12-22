namespace RoadRegistry.IntegrationV2.Projections;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RoadRegistry.Infrastructure.MartenDb.Projections;
using Schema;

// The same projection a second time, filling the shadow copy of the read model in the 'integration_road_v2_temp' schema
// while the live one keeps serving. See RoadNetworkChangesPbsTempProjection. Run by
// Projections:IntegrationV2:Shadow:Enabled, promoted through POST projections/{id}/promote.
public sealed class RoadNetworkChangesIntegrationV2TempProjection : RoadNetworkChangesIntegrationV2Projection
{
    public RoadNetworkChangesIntegrationV2TempProjection(
        int batchSize,
        ILoggerFactory loggerFactory,
        IDbContextFactory<IntegrationV2Context> dbContextFactory,
        ProjectionCatchUpOptions? catchUpOptions = null)
        : base(batchSize, loggerFactory, dbContextFactory, catchUpOptions)
    {
    }
}
