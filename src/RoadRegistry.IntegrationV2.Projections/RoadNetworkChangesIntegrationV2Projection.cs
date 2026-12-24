namespace RoadRegistry.IntegrationV2.Projections;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RoadRegistry.Infrastructure.MartenDb.Projections;
using Schema;

public class RoadNetworkChangesIntegrationV2Projection : DbContextBackedRoadNetworkChangesProjection<IntegrationV2Context>
{
    public RoadNetworkChangesIntegrationV2Projection(int batchSize, ILoggerFactory loggerFactory, IDbContextFactory<IntegrationV2Context> dbContextFactory, ProjectionCatchUpOptions? catchUpOptions = null)
        : base(dbContextFactory,
            [
                new OrganizationIntegrationV2Projection(),
                new V1CreatedOnIntegrationV2Projection(),
                new RoadNodeIntegrationV2Projection(),
                new RoadSegmentIntegrationV2Projection(),
                new GradeJunctionIntegrationV2Projection(),
                new GradeSeparatedJunctionIntegrationV2Projection(),
                new UnjustifiedObjectsIntegrationV2Projection()
            ], loggerFactory,
            batchSize: batchSize,
            catchUpOptions: catchUpOptions)
    {
    }
}
