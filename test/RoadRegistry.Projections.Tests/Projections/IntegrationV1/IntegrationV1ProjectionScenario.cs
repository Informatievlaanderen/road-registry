namespace RoadRegistry.Projections.Tests.Projections.IntegrationV1;

using RoadRegistry.Infrastructure.MartenDb.Projections;
using RoadRegistry.IntegrationV1.Schema;
using RoadRegistry.Projections.Tests.Projections.IntegrationV2;

public class IntegrationV1ProjectionScenario(params IRoadNetworkChangesProjection<IntegrationV1Context>[] projections)
    : IntegrationProjectionScenario<IntegrationV1Context>(options => new IntegrationV1Context(options), projections);
