using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RoadRegistry.IntegrationV2.Schema.Migrations
{
    /// <inheritdoc />
    public partial class AddUnjustifiedObjects : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "unjustified_grade_junctions",
                schema: "integration_road_v2",
                columns: table => new
                {
                    grade_junction_id = table.Column<int>(type: "integer", nullable: false),
                    road_segment_id_1 = table.Column<int>(type: "integer", nullable: false),
                    road_segment_id_2 = table.Column<int>(type: "integer", nullable: false),
                    detected_on_timestamp = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_unjustified_grade_junctions", x => x.grade_junction_id);
                });

            migrationBuilder.CreateTable(
                name: "unjustified_validation_road_nodes",
                schema: "integration_road_v2",
                columns: table => new
                {
                    road_node_id = table.Column<int>(type: "integer", nullable: false),
                    road_segment_id_1 = table.Column<int>(type: "integer", nullable: false),
                    road_segment_id_2 = table.Column<int>(type: "integer", nullable: false),
                    detected_on_timestamp = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_unjustified_validation_road_nodes", x => x.road_node_id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_unjustified_grade_junctions_road_segment_id_1",
                schema: "integration_road_v2",
                table: "unjustified_grade_junctions",
                column: "road_segment_id_1");

            migrationBuilder.CreateIndex(
                name: "IX_unjustified_grade_junctions_road_segment_id_2",
                schema: "integration_road_v2",
                table: "unjustified_grade_junctions",
                column: "road_segment_id_2");

            migrationBuilder.CreateIndex(
                name: "IX_unjustified_validation_road_nodes_road_segment_id_1",
                schema: "integration_road_v2",
                table: "unjustified_validation_road_nodes",
                column: "road_segment_id_1");

            migrationBuilder.CreateIndex(
                name: "IX_unjustified_validation_road_nodes_road_segment_id_2",
                schema: "integration_road_v2",
                table: "unjustified_validation_road_nodes",
                column: "road_segment_id_2");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "unjustified_grade_junctions",
                schema: "integration_road_v2");

            migrationBuilder.DropTable(
                name: "unjustified_validation_road_nodes",
                schema: "integration_road_v2");
        }
    }
}
