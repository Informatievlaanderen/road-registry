namespace RoadRegistry.Projections.Tests.Projections.IntegrationV2;

using RoadRegistry.Infrastructure.MartenDb.Projections;
using RoadRegistry.IntegrationV2.Schema;

public class IntegrationV2ProjectionScenario(params IRoadNetworkChangesProjection<IntegrationV2Context>[] projections)
    : IntegrationProjectionScenario<IntegrationV2Context>(options => new IntegrationV2Context(options), projections);
