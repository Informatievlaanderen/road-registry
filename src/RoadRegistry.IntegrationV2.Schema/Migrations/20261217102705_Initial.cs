using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NetTopologySuite.Geometries;

#nullable disable

namespace RoadRegistry.IntegrationV2.Schema.Migrations
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "integration_road_v2");

            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:PostgresExtension:postgis", ",,");

            migrationBuilder.CreateTable(
                name: "grade_junction_latest_items",
                schema: "integration_road_v2",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    road_segment_id_1 = table.Column<int>(type: "integer", nullable: false),
                    road_segment_id_2 = table.Column<int>(type: "integer", nullable: false),
                    geometry = table.Column<Geometry>(type: "geometry(Geometry,3812)", nullable: false),
                    is_removed = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    organization_id = table.Column<string>(type: "text", nullable: true),
                    version_as_string = table.Column<string>(type: "text", nullable: false),
                    version_timestamp = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_on_as_string = table.Column<string>(type: "text", nullable: false),
                    created_on_timestamp = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_grade_junction_latest_items", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "grade_separated_junction_latest_items",
                schema: "integration_road_v2",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    lower_road_segment_id = table.Column<int>(type: "integer", nullable: false),
                    upper_road_segment_id = table.Column<int>(type: "integer", nullable: false),
                    type_id = table.Column<int>(type: "integer", nullable: false),
                    type_label = table.Column<string>(type: "text", nullable: false),
                    geometry = table.Column<Geometry>(type: "geometry(Geometry,3812)", nullable: true),
                    is_removed = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    organization_id = table.Column<string>(type: "text", nullable: true),
                    version_as_string = table.Column<string>(type: "text", nullable: false),
                    version_timestamp = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_on_as_string = table.Column<string>(type: "text", nullable: false),
                    created_on_timestamp = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_grade_separated_junction_latest_items", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "organization_latest_items",
                schema: "integration_road_v2",
                columns: table => new
                {
                    code = table.Column<string>(type: "text", nullable: false),
                    name = table.Column<string>(type: "text", nullable: true),
                    ovo_code = table.Column<string>(type: "text", nullable: true),
                    kbo_number = table.Column<string>(type: "text", nullable: true),
                    is_maintainer = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    is_removed = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    organization_id = table.Column<string>(type: "text", nullable: true),
                    version_as_string = table.Column<string>(type: "text", nullable: false),
                    version_timestamp = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_on_as_string = table.Column<string>(type: "text", nullable: false),
                    created_on_timestamp = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_organization_latest_items", x => x.code);
                });

            migrationBuilder.CreateTable(
                name: "ProjectionStates",
                schema: "integration_road_v2",
                columns: table => new
                {
                    Name = table.Column<string>(type: "text", nullable: false),
                    Position = table.Column<long>(type: "bigint", nullable: false),
                    DesiredState = table.Column<string>(type: "text", nullable: true),
                    DesiredStateChangedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ErrorMessage = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProjectionStates", x => x.Name);
                });

            migrationBuilder.CreateTable(
                name: "road_node_latest_items",
                schema: "integration_road_v2",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    type_id = table.Column<int>(type: "integer", nullable: true),
                    type_label = table.Column<string>(type: "text", nullable: true),
                    grensknoop = table.Column<bool>(type: "boolean", nullable: false),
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
                    bounding_box_minimum_y = table.Column<double>(type: "double precision", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_road_node_latest_items", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "road_segment_latest_items",
                schema: "integration_road_v2",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    status_id = table.Column<int>(type: "integer", nullable: false),
                    status_label = table.Column<string>(type: "text", nullable: false),
                    start_node_id = table.Column<int>(type: "integer", nullable: true),
                    end_node_id = table.Column<int>(type: "integer", nullable: true),
                    attributes = table.Column<string>(type: "jsonb", nullable: false),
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
                    bounding_box_minimum_y = table.Column<double>(type: "double precision", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_road_segment_latest_items", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "v1_created_on",
                schema: "integration_road_v2",
                columns: table => new
                {
                    object_type = table.Column<string>(type: "text", nullable: false),
                    id = table.Column<int>(type: "integer", nullable: false),
                    created_on_timestamp = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_v1_created_on", x => new { x.object_type, x.id });
                });

            migrationBuilder.CreateIndex(
                name: "IX_grade_junction_latest_items_geometry",
                schema: "integration_road_v2",
                table: "grade_junction_latest_items",
                column: "geometry")
                .Annotation("Npgsql:IndexMethod", "GIST");

            migrationBuilder.CreateIndex(
                name: "IX_grade_junction_latest_items_is_removed",
                schema: "integration_road_v2",
                table: "grade_junction_latest_items",
                column: "is_removed");

            migrationBuilder.CreateIndex(
                name: "IX_grade_junction_latest_items_road_segment_id_1",
                schema: "integration_road_v2",
                table: "grade_junction_latest_items",
                column: "road_segment_id_1");

            migrationBuilder.CreateIndex(
                name: "IX_grade_junction_latest_items_road_segment_id_2",
                schema: "integration_road_v2",
                table: "grade_junction_latest_items",
                column: "road_segment_id_2");

            migrationBuilder.CreateIndex(
                name: "IX_grade_junction_latest_items_version_timestamp",
                schema: "integration_road_v2",
                table: "grade_junction_latest_items",
                column: "version_timestamp");

            migrationBuilder.CreateIndex(
                name: "IX_grade_separated_junction_latest_items_geometry",
                schema: "integration_road_v2",
                table: "grade_separated_junction_latest_items",
                column: "geometry")
                .Annotation("Npgsql:IndexMethod", "GIST");

            migrationBuilder.CreateIndex(
                name: "IX_grade_separated_junction_latest_items_is_removed",
                schema: "integration_road_v2",
                table: "grade_separated_junction_latest_items",
                column: "is_removed");

            migrationBuilder.CreateIndex(
                name: "IX_grade_separated_junction_latest_items_lower_road_segment_id",
                schema: "integration_road_v2",
                table: "grade_separated_junction_latest_items",
                column: "lower_road_segment_id");

            migrationBuilder.CreateIndex(
                name: "IX_grade_separated_junction_latest_items_type_id",
                schema: "integration_road_v2",
                table: "grade_separated_junction_latest_items",
                column: "type_id");

            migrationBuilder.CreateIndex(
                name: "IX_grade_separated_junction_latest_items_upper_road_segment_id",
                schema: "integration_road_v2",
                table: "grade_separated_junction_latest_items",
                column: "upper_road_segment_id");

            migrationBuilder.CreateIndex(
                name: "IX_grade_separated_junction_latest_items_version_timestamp",
                schema: "integration_road_v2",
                table: "grade_separated_junction_latest_items",
                column: "version_timestamp");

            migrationBuilder.CreateIndex(
                name: "IX_organization_latest_items_is_maintainer",
                schema: "integration_road_v2",
                table: "organization_latest_items",
                column: "is_maintainer");

            migrationBuilder.CreateIndex(
                name: "IX_organization_latest_items_is_removed",
                schema: "integration_road_v2",
                table: "organization_latest_items",
                column: "is_removed");

            migrationBuilder.CreateIndex(
                name: "IX_organization_latest_items_ovo_code",
                schema: "integration_road_v2",
                table: "organization_latest_items",
                column: "ovo_code");

            migrationBuilder.CreateIndex(
                name: "IX_organization_latest_items_version_timestamp",
                schema: "integration_road_v2",
                table: "organization_latest_items",
                column: "version_timestamp");

            migrationBuilder.CreateIndex(
                name: "IX_road_node_latest_items_geometry",
                schema: "integration_road_v2",
                table: "road_node_latest_items",
                column: "geometry")
                .Annotation("Npgsql:IndexMethod", "GIST");

            migrationBuilder.CreateIndex(
                name: "IX_road_node_latest_items_is_removed",
                schema: "integration_road_v2",
                table: "road_node_latest_items",
                column: "is_removed");

            migrationBuilder.CreateIndex(
                name: "IX_road_node_latest_items_type_id",
                schema: "integration_road_v2",
                table: "road_node_latest_items",
                column: "type_id");

            migrationBuilder.CreateIndex(
                name: "IX_road_node_latest_items_version_timestamp",
                schema: "integration_road_v2",
                table: "road_node_latest_items",
                column: "version_timestamp");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_latest_items_end_node_id",
                schema: "integration_road_v2",
                table: "road_segment_latest_items",
                column: "end_node_id");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_latest_items_geometry",
                schema: "integration_road_v2",
                table: "road_segment_latest_items",
                column: "geometry")
                .Annotation("Npgsql:IndexMethod", "GIST");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_latest_items_is_removed",
                schema: "integration_road_v2",
                table: "road_segment_latest_items",
                column: "is_removed");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_latest_items_start_node_id",
                schema: "integration_road_v2",
                table: "road_segment_latest_items",
                column: "start_node_id");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_latest_items_status_id",
                schema: "integration_road_v2",
                table: "road_segment_latest_items",
                column: "status_id");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_latest_items_version_timestamp",
                schema: "integration_road_v2",
                table: "road_segment_latest_items",
                column: "version_timestamp");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "grade_junction_latest_items",
                schema: "integration_road_v2");

            migrationBuilder.DropTable(
                name: "grade_separated_junction_latest_items",
                schema: "integration_road_v2");

            migrationBuilder.DropTable(
                name: "organization_latest_items",
                schema: "integration_road_v2");

            migrationBuilder.DropTable(
                name: "ProjectionStates",
                schema: "integration_road_v2");

            migrationBuilder.DropTable(
                name: "road_node_latest_items",
                schema: "integration_road_v2");

            migrationBuilder.DropTable(
                name: "road_segment_latest_items",
                schema: "integration_road_v2");

            migrationBuilder.DropTable(
                name: "v1_created_on",
                schema: "integration_road_v2");
        }
    }
}
