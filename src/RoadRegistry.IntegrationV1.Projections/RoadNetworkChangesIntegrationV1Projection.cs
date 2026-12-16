namespace RoadRegistry.IntegrationV1.Projections;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RoadRegistry.Infrastructure.MartenDb.Projections;
using Schema;

public class RoadNetworkChangesIntegrationV1Projection : DbContextBackedRoadNetworkChangesProjection<IntegrationV1Context>
{
    public RoadNetworkChangesIntegrationV1Projection(int batchSize, ILoggerFactory loggerFactory, IDbContextFactory<IntegrationV1Context> dbContextFactory, ProjectionCatchUpOptions? catchUpOptions = null)
        : base(dbContextFactory,
            [
                new RoadNodeIntegrationV1Projection(),
                new RoadSegmentIntegrationV1Projection(),
                new GradeSeparatedJunctionIntegrationV1Projection()
            ], loggerFactory,
            batchSize: batchSize,
            catchUpOptions: catchUpOptions)
    {
    }
}
