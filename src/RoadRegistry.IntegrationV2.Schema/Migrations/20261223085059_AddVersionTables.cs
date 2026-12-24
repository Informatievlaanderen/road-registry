using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NetTopologySuite.Geometries;

#nullable disable

namespace RoadRegistry.IntegrationV2.Schema.Migrations
{
    /// <inheritdoc />
    public partial class AddVersionTables : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "grade_junction_versions",
                schema: "integration_road_v2",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    position = table.Column<long>(type: "bigint", nullable: false),
                    is_removed = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    organization_id = table.Column<string>(type: "text", nullable: true),
                    version_as_string = table.Column<string>(type: "text", nullable: false),
                    version_timestamp = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_on_as_string = table.Column<string>(type: "text", nullable: false),
                    created_on_timestamp = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    road_segment_id_1 = table.Column<int>(type: "integer", nullable: false),
                    road_segment_id_2 = table.Column<int>(type: "integer", nullable: false),
                    geometry = table.Column<Geometry>(type: "geometry(Geometry,3812)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_grade_junction_versions", x => new { x.position, x.id });
                });

            migrationBuilder.CreateTable(
                name: "grade_separated_junction_versions",
                schema: "integration_road_v2",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    position = table.Column<long>(type: "bigint", nullable: false),
                    is_removed = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    organization_id = table.Column<string>(type: "text", nullable: true),
                    version_as_string = table.Column<string>(type: "text", nullable: false),
                    version_timestamp = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_on_as_string = table.Column<string>(type: "text", nullable: false),
                    created_on_timestamp = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    lower_road_segment_id = table.Column<int>(type: "integer", nullable: false),
                    upper_road_segment_id = table.Column<int>(type: "integer", nullable: false),
                    type_id = table.Column<int>(type: "integer", nullable: false),
                    type_label = table.Column<string>(type: "text", nullable: false),
                    geometry = table.Column<Geometry>(type: "geometry(Geometry,3812)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_grade_separated_junction_versions", x => new { x.position, x.id });
                });

            migrationBuilder.CreateTable(
                name: "organization_versions",
                schema: "integration_road_v2",
                columns: table => new
                {
                    code = table.Column<string>(type: "text", nullable: false),
                    position = table.Column<long>(type: "bigint", nullable: false),
                    is_removed = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    organization_id = table.Column<string>(type: "text", nullable: true),
                    version_as_string = table.Column<string>(type: "text", nullable: false),
                    version_timestamp = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_on_as_string = table.Column<string>(type: "text", nullable: false),
                    created_on_timestamp = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    name = table.Column<string>(type: "text", nullable: true),
                    ovo_code = table.Column<string>(type: "text", nullable: true),
                    kbo_number = table.Column<string>(type: "text", nullable: true),
                    is_maintainer = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_organization_versions", x => new { x.position, x.code });
                });

            migrationBuilder.CreateTable(
                name: "road_node_versions",
                schema: "integration_road_v2",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    position = table.Column<long>(type: "bigint", nullable: false),
                    is_removed = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    organization_id = table.Column<string>(type: "text", nullable: true),
                    version_as_string = table.Column<string>(type: "text", nullable: false),
                    version_timestamp = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_on_as_string = table.Column<string>(type: "text", nullable: false),
                    created_on_timestamp = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    geometry = table.Column<Geometry>(type: "geometry(Geometry,3812)", nullable: false),
                    bounding_box_maximum_x = table.Column<double>(type: "double precision", nullable: false),
                    bounding_box_maximum_y = table.Column<double>(type: "double precision", nullable: false),
                    bounding_box_minimum_x = table.Column<double>(type: "double precision", nullable: false),
                    bounding_box_minimum_y = table.Column<double>(type: "double precision", nullable: false),
                    type_id = table.Column<int>(type: "integer", nullable: true),
                    type_label = table.Column<string>(type: "text", nullable: true),
                    grensknoop = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_road_node_versions", x => new { x.position, x.id });
                });

            migrationBuilder.CreateTable(
                name: "road_segment_versions",
                schema: "integration_road_v2",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    position = table.Column<long>(type: "bigint", nullable: false),
                    is_removed = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    organization_id = table.Column<string>(type: "text", nullable: true),
                    version_as_string = table.Column<string>(type: "text", nullable: false),
                    version_timestamp = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_on_as_string = table.Column<string>(type: "text", nullable: false),
                    created_on_timestamp = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    geometry = table.Column<Geometry>(type: "geometry(Geometry,3812)", nullable: false),
                    bounding_box_maximum_x = table.Column<double>(type: "double precision", nullable: false),
                    bounding_box_maximum_y = table.Column<double>(type: "double precision", nullable: false),
                    bounding_box_minimum_x = table.Column<double>(type: "double precision", nullable: false),
                    bounding_box_minimum_y = table.Column<double>(type: "double precision", nullable: false),
                    status_id = table.Column<int>(type: "integer", nullable: false),
                    status_label = table.Column<string>(type: "text", nullable: false),
                    start_node_id = table.Column<int>(type: "integer", nullable: true),
                    end_node_id = table.Column<int>(type: "integer", nullable: true),
                    attributes = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_road_segment_versions", x => new { x.position, x.id });
                });

            migrationBuilder.CreateIndex(
                name: "IX_grade_junction_versions_geometry",
                schema: "integration_road_v2",
                table: "grade_junction_versions",
                column: "geometry")
                .Annotation("Npgsql:IndexMethod", "GIST");

            migrationBuilder.CreateIndex(
                name: "IX_grade_junction_versions_id",
                schema: "integration_road_v2",
                table: "grade_junction_versions",
                column: "id");

            migrationBuilder.CreateIndex(
                name: "IX_grade_junction_versions_is_removed",
                schema: "integration_road_v2",
                table: "grade_junction_versions",
                column: "is_removed");

            migrationBuilder.CreateIndex(
                name: "IX_grade_junction_versions_road_segment_id_1",
                schema: "integration_road_v2",
                table: "grade_junction_versions",
                column: "road_segment_id_1");

            migrationBuilder.CreateIndex(
                name: "IX_grade_junction_versions_road_segment_id_2",
                schema: "integration_road_v2",
                table: "grade_junction_versions",
                column: "road_segment_id_2");

            migrationBuilder.CreateIndex(
                name: "IX_grade_junction_versions_version_timestamp",
                schema: "integration_road_v2",
                table: "grade_junction_versions",
                column: "version_timestamp");

            migrationBuilder.CreateIndex(
                name: "IX_grade_separated_junction_versions_geometry",
                schema: "integration_road_v2",
                table: "grade_separated_junction_versions",
                column: "geometry")
                .Annotation("Npgsql:IndexMethod", "GIST");

            migrationBuilder.CreateIndex(
                name: "IX_grade_separated_junction_versions_id",
                schema: "integration_road_v2",
                table: "grade_separated_junction_versions",
                column: "id");

            migrationBuilder.CreateIndex(
                name: "IX_grade_separated_junction_versions_is_removed",
                schema: "integration_road_v2",
                table: "grade_separated_junction_versions",
                column: "is_removed");

            migrationBuilder.CreateIndex(
                name: "IX_grade_separated_junction_versions_lower_road_segment_id",
                schema: "integration_road_v2",
                table: "grade_separated_junction_versions",
                column: "lower_road_segment_id");

            migrationBuilder.CreateIndex(
                name: "IX_grade_separated_junction_versions_type_id",
                schema: "integration_road_v2",
                table: "grade_separated_junction_versions",
                column: "type_id");

            migrationBuilder.CreateIndex(
                name: "IX_grade_separated_junction_versions_upper_road_segment_id",
                schema: "integration_road_v2",
                table: "grade_separated_junction_versions",
                column: "upper_road_segment_id");

            migrationBuilder.CreateIndex(
                name: "IX_grade_separated_junction_versions_version_timestamp",
                schema: "integration_road_v2",
                table: "grade_separated_junction_versions",
                column: "version_timestamp");

            migrationBuilder.CreateIndex(
                name: "IX_organization_versions_code",
                schema: "integration_road_v2",
                table: "organization_versions",
                column: "code");

            migrationBuilder.CreateIndex(
                name: "IX_organization_versions_is_maintainer",
                schema: "integration_road_v2",
                table: "organization_versions",
                column: "is_maintainer");

            migrationBuilder.CreateIndex(
                name: "IX_organization_versions_is_removed",
                schema: "integration_road_v2",
                table: "organization_versions",
                column: "is_removed");

            migrationBuilder.CreateIndex(
                name: "IX_organization_versions_ovo_code",
                schema: "integration_road_v2",
                table: "organization_versions",
                column: "ovo_code");

            migrationBuilder.CreateIndex(
                name: "IX_organization_versions_version_timestamp",
                schema: "integration_road_v2",
                table: "organization_versions",
                column: "version_timestamp");

            migrationBuilder.CreateIndex(
                name: "IX_road_node_versions_geometry",
                schema: "integration_road_v2",
                table: "road_node_versions",
                column: "geometry")
                .Annotation("Npgsql:IndexMethod", "GIST");

            migrationBuilder.CreateIndex(
                name: "IX_road_node_versions_id",
                schema: "integration_road_v2",
                table: "road_node_versions",
                column: "id");

            migrationBuilder.CreateIndex(
                name: "IX_road_node_versions_is_removed",
                schema: "integration_road_v2",
                table: "road_node_versions",
                column: "is_removed");

            migrationBuilder.CreateIndex(
                name: "IX_road_node_versions_type_id",
                schema: "integration_road_v2",
                table: "road_node_versions",
                column: "type_id");

            migrationBuilder.CreateIndex(
                name: "IX_road_node_versions_version_timestamp",
                schema: "integration_road_v2",
                table: "road_node_versions",
                column: "version_timestamp");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_versions_end_node_id",
                schema: "integration_road_v2",
                table: "road_segment_versions",
                column: "end_node_id");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_versions_geometry",
                schema: "integration_road_v2",
                table: "road_segment_versions",
                column: "geometry")
                .Annotation("Npgsql:IndexMethod", "GIST");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_versions_id",
                schema: "integration_road_v2",
                table: "road_segment_versions",
                column: "id");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_versions_is_removed",
                schema: "integration_road_v2",
                table: "road_segment_versions",
                column: "is_removed");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_versions_start_node_id",
                schema: "integration_road_v2",
                table: "road_segment_versions",
                column: "start_node_id");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_versions_status_id",
                schema: "integration_road_v2",
                table: "road_segment_versions",
                column: "status_id");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_versions_version_timestamp",
                schema: "integration_road_v2",
                table: "road_segment_versions",
                column: "version_timestamp");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "grade_junction_versions",
                schema: "integration_road_v2");

            migrationBuilder.DropTable(
                name: "grade_separated_junction_versions",
                schema: "integration_road_v2");

            migrationBuilder.DropTable(
                name: "organization_versions",
                schema: "integration_road_v2");

            migrationBuilder.DropTable(
                name: "road_node_versions",
                schema: "integration_road_v2");

            migrationBuilder.DropTable(
                name: "road_segment_versions",
                schema: "integration_road_v2");
        }
    }
}
