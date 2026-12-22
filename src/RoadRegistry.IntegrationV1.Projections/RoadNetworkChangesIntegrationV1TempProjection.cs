namespace RoadRegistry.IntegrationV1.Projections;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RoadRegistry.Infrastructure.MartenDb.Projections;
using Schema;

// The same projection a second time, filling the shadow copy of the read model in the 'integration_road_v1_temp' schema
// while the live one keeps serving. See RoadNetworkChangesPbsTempProjection. Run by
// Projections:IntegrationV1:Shadow:Enabled, promoted through POST projections/{id}/promote.
public sealed class RoadNetworkChangesIntegrationV1TempProjection : RoadNetworkChangesIntegrationV1Projection
{
    public RoadNetworkChangesIntegrationV1TempProjection(
        int batchSize,
        ILoggerFactory loggerFactory,
        IDbContextFactory<IntegrationV1Context> dbContextFactory,
        ProjectionCatchUpOptions? catchUpOptions = null)
        : base(batchSize, loggerFactory, dbContextFactory, catchUpOptions)
    {
    }
}
