namespace RoadRegistry.Projector.Tests.Projections;

using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using RoadRegistry.IntegrationV1.Schema;
using RoadRegistry.IntegrationV2.Schema;
using RoadRegistry.Projector.Projections;
using RoadRegistry.WmsWfsV1Inwinning;
using RoadRegistry.WmsWfsV1Inwinning.Records;
using RoadRegistry.WmsWfsV2.Schema;

public class TablesToTruncateTests
{
    // Only the model is needed: building it does not connect.
    private const string ConnectionString = "Server=localhost;Database=unused;Trusted_Connection=True;";

    [Fact]
    public void WmsWfsV1InwinningTruncatesOnlyItsOwnListsAndNeverTheV1Tables()
    {
        using var context = new WmsWfsV1InwinningContext(new DbContextOptionsBuilder<WmsWfsV1InwinningContext>()
            .UseSqlServer(ConnectionString)
            .Options);

        var tables = ProjectionsController.GetTablesToTruncate(context, excludeEntity: null);

        tables.Should().BeEquivalentTo("[RoadRegistry].[CompletedRoadSegments]", "[RoadRegistry].[CompletedRoadNodes]");
    }

    [Fact]
    public void AnExcludedEntityIsNotTruncated()
    {
        using var context = new WmsWfsV1InwinningContext(new DbContextOptionsBuilder<WmsWfsV1InwinningContext>()
            .UseSqlServer(ConnectionString)
            .Options);

        var tables = ProjectionsController.GetTablesToTruncate(context, clrType => clrType == typeof(CompletedRoadNodeRecord));

        tables.Should().BeEquivalentTo("[RoadRegistry].[CompletedRoadSegments]");
    }

    [Fact]
    public void WmsWfsV2TruncatesItsTablesButNotItsProjectionStates()
    {
        using var context = new WmsWfsV2Context(new DbContextOptionsBuilder<WmsWfsV2Context>()
            .UseSqlServer(ConnectionString, o => o.UseNetTopologySuite())
            .Options);

        var tables = ProjectionsController.GetTablesToTruncate(context, excludeEntity: null);

        tables.Should().Contain("[road].[Wegsegmenten]")
            .And.NotContain(table => table.EndsWith("[ProjectionStates]"));
    }

    [Fact]
    public void IntegrationV1TruncatesOnlyItsOwnSchema()
    {
        using var context = new IntegrationV1Context(new DbContextOptionsBuilder<IntegrationV1Context>()
            .UseNpgsql("Host=localhost;Database=unused", o => o.UseNetTopologySuite())
            .Options);

        var tables = ProjectionsController.GetTablesToTruncate(context, excludeEntity: null);

        tables.Should().Contain("integration_road_v1.road_segment_latest_items")
            .And.OnlyContain(table => table.StartsWith("integration_road_v1."))
            .And.Contain("integration_road_v1.migrated_object")
            .And.Contain("integration_road_v1.road_segment_versions")
            .And.Contain("integration_road_v1.road_segment_lane_attribute_versions");
    }

    [Fact]
    public void IntegrationV2TruncatesOnlyItsOwnSchema()
    {
        using var context = new IntegrationV2Context(new DbContextOptionsBuilder<IntegrationV2Context>()
            .UseNpgsql("Host=localhost;Database=unused", o => o.UseNetTopologySuite())
            .Options);

        var tables = ProjectionsController.GetTablesToTruncate(context, excludeEntity: null);

        tables.Should().Contain("integration_road_v2.road_segment_latest_items")
            .And.OnlyContain(table => table.StartsWith("integration_road_v2."))
            .And.Contain("integration_road_v2.v1_created_on")
            .And.Contain("integration_road_v2.road_segment_versions")
            .And.Contain("integration_road_v2.organization_versions")
            .And.Contain("integration_road_v2.unjustified_validation_road_nodes")
            .And.Contain("integration_road_v2.unjustified_grade_junctions");
    }
}
