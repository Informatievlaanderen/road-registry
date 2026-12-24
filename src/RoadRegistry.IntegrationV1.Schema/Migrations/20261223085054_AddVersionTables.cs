using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NetTopologySuite.Geometries;

#nullable disable

namespace RoadRegistry.IntegrationV1.Schema.Migrations
{
    /// <inheritdoc />
    public partial class AddVersionTables : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "grade_separated_junction_versions",
                schema: "integration_road_v1",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    position = table.Column<long>(type: "bigint", nullable: false),
                    is_migrated = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    is_removed = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    organization_id = table.Column<string>(type: "text", nullable: true),
                    version_as_string = table.Column<string>(type: "text", nullable: false),
                    version_timestamp = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_on_as_string = table.Column<string>(type: "text", nullable: false),
                    created_on_timestamp = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    lower_road_segment_id = table.Column<int>(type: "integer", nullable: false),
                    upper_road_segment_id = table.Column<int>(type: "integer", nullable: false),
                    type_id = table.Column<int>(type: "integer", nullable: false),
                    type_label = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_grade_separated_junction_versions", x => new { x.position, x.id });
                });

            migrationBuilder.CreateTable(
                name: "road_node_versions",
                schema: "integration_road_v1",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    position = table.Column<long>(type: "bigint", nullable: false),
                    is_migrated = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    is_removed = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    organization_id = table.Column<string>(type: "text", nullable: true),
                    version_as_string = table.Column<string>(type: "text", nullable: false),
                    version_timestamp = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_on_as_string = table.Column<string>(type: "text", nullable: false),
                    created_on_timestamp = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    geometry = table.Column<Geometry>(type: "geometry(Geometry,31370)", nullable: false),
                    bounding_box_maximum_x = table.Column<double>(type: "double precision", nullable: false),
                    bounding_box_maximum_y = table.Column<double>(type: "double precision", nullable: false),
                    bounding_box_minimum_x = table.Column<double>(type: "double precision", nullable: false),
                    bounding_box_minimum_y = table.Column<double>(type: "double precision", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    type_id = table.Column<int>(type: "integer", nullable: false),
                    type_label = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_road_node_versions", x => new { x.position, x.id });
                });

            migrationBuilder.CreateTable(
                name: "road_segment_versions",
                schema: "integration_road_v1",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    position = table.Column<long>(type: "bigint", nullable: false),
                    is_migrated = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    is_removed = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    organization_id = table.Column<string>(type: "text", nullable: true),
                    version_as_string = table.Column<string>(type: "text", nullable: false),
                    version_timestamp = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_on_as_string = table.Column<string>(type: "text", nullable: false),
                    created_on_timestamp = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    geometry = table.Column<Geometry>(type: "geometry(Geometry,31370)", nullable: false),
                    bounding_box_maximum_x = table.Column<double>(type: "double precision", nullable: false),
                    bounding_box_maximum_y = table.Column<double>(type: "double precision", nullable: false),
                    bounding_box_minimum_x = table.Column<double>(type: "double precision", nullable: false),
                    bounding_box_minimum_y = table.Column<double>(type: "double precision", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    geometry_version = table.Column<int>(type: "integer", nullable: false),
                    start_node_id = table.Column<int>(type: "integer", nullable: false),
                    end_node_id = table.Column<int>(type: "integer", nullable: false),
                    status_id = table.Column<int>(type: "integer", nullable: false),
                    status_label = table.Column<string>(type: "text", nullable: false),
                    method_id = table.Column<int>(type: "integer", nullable: false),
                    method_label = table.Column<string>(type: "text", nullable: false),
                    morphology_id = table.Column<int>(type: "integer", nullable: false),
                    morphology_label = table.Column<string>(type: "text", nullable: false),
                    category_id = table.Column<string>(type: "text", nullable: false),
                    category_label = table.Column<string>(type: "text", nullable: false),
                    access_restriction_id = table.Column<int>(type: "integer", nullable: false),
                    access_restriction_label = table.Column<string>(type: "text", nullable: false),
                    maintainer_id = table.Column<string>(type: "text", nullable: false),
                    left_side_street_name_id = table.Column<int>(type: "integer", nullable: true),
                    right_side_street_name_id = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_road_segment_versions", x => new { x.position, x.id });
                });

            migrationBuilder.CreateTable(
                name: "road_segment_european_road_attribute_versions",
                schema: "integration_road_v1",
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
                    road_segment_id = table.Column<int>(type: "integer", nullable: false),
                    number = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_road_segment_european_road_attribute_versions", x => new { x.position, x.id });
                    table.ForeignKey(
                        name: "FK_road_segment_european_road_attribute_versions_road_segment_~",
                        columns: x => new { x.position, x.road_segment_id },
                        principalSchema: "integration_road_v1",
                        principalTable: "road_segment_versions",
                        principalColumns: new[] { "position", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "road_segment_lane_attribute_versions",
                schema: "integration_road_v1",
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
                    road_segment_id = table.Column<int>(type: "integer", nullable: false),
                    as_of_geometry_version = table.Column<int>(type: "integer", nullable: false),
                    from_position = table.Column<double>(type: "double precision", nullable: false),
                    to_position = table.Column<double>(type: "double precision", nullable: false),
                    count = table.Column<int>(type: "integer", nullable: false),
                    direction_id = table.Column<int>(type: "integer", nullable: false),
                    direction_label = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_road_segment_lane_attribute_versions", x => new { x.position, x.id });
                    table.ForeignKey(
                        name: "FK_road_segment_lane_attribute_versions_road_segment_versions_~",
                        columns: x => new { x.position, x.road_segment_id },
                        principalSchema: "integration_road_v1",
                        principalTable: "road_segment_versions",
                        principalColumns: new[] { "position", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "road_segment_national_road_attribute_versions",
                schema: "integration_road_v1",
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
                    road_segment_id = table.Column<int>(type: "integer", nullable: false),
                    number = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_road_segment_national_road_attribute_versions", x => new { x.position, x.id });
                    table.ForeignKey(
                        name: "FK_road_segment_national_road_attribute_versions_road_segment_~",
                        columns: x => new { x.position, x.road_segment_id },
                        principalSchema: "integration_road_v1",
                        principalTable: "road_segment_versions",
                        principalColumns: new[] { "position", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "road_segment_numbered_road_attribute_versions",
                schema: "integration_road_v1",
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
                    road_segment_id = table.Column<int>(type: "integer", nullable: false),
                    number = table.Column<string>(type: "text", nullable: false),
                    direction_id = table.Column<int>(type: "integer", nullable: false),
                    direction_label = table.Column<string>(type: "text", nullable: false),
                    sequence_number = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_road_segment_numbered_road_attribute_versions", x => new { x.position, x.id });
                    table.ForeignKey(
                        name: "FK_road_segment_numbered_road_attribute_versions_road_segment_~",
                        columns: x => new { x.position, x.road_segment_id },
                        principalSchema: "integration_road_v1",
                        principalTable: "road_segment_versions",
                        principalColumns: new[] { "position", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "road_segment_surface_attribute_versions",
                schema: "integration_road_v1",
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
                    road_segment_id = table.Column<int>(type: "integer", nullable: false),
                    as_of_geometry_version = table.Column<int>(type: "integer", nullable: false),
                    from_position = table.Column<double>(type: "double precision", nullable: false),
                    to_position = table.Column<double>(type: "double precision", nullable: false),
                    type_id = table.Column<int>(type: "integer", nullable: false),
                    type_label = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_road_segment_surface_attribute_versions", x => new { x.position, x.id });
                    table.ForeignKey(
                        name: "FK_road_segment_surface_attribute_versions_road_segment_versio~",
                        columns: x => new { x.position, x.road_segment_id },
                        principalSchema: "integration_road_v1",
                        principalTable: "road_segment_versions",
                        principalColumns: new[] { "position", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "road_segment_width_attribute_versions",
                schema: "integration_road_v1",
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
                    road_segment_id = table.Column<int>(type: "integer", nullable: false),
                    as_of_geometry_version = table.Column<int>(type: "integer", nullable: false),
                    from_position = table.Column<double>(type: "double precision", nullable: false),
                    to_position = table.Column<double>(type: "double precision", nullable: false),
                    width = table.Column<int>(type: "integer", nullable: false),
                    width_label = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_road_segment_width_attribute_versions", x => new { x.position, x.id });
                    table.ForeignKey(
                        name: "FK_road_segment_width_attribute_versions_road_segment_versions~",
                        columns: x => new { x.position, x.road_segment_id },
                        principalSchema: "integration_road_v1",
                        principalTable: "road_segment_versions",
                        principalColumns: new[] { "position", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_grade_separated_junction_versions_id",
                schema: "integration_road_v1",
                table: "grade_separated_junction_versions",
                column: "id");

            migrationBuilder.CreateIndex(
                name: "IX_grade_separated_junction_versions_is_migrated",
                schema: "integration_road_v1",
                table: "grade_separated_junction_versions",
                column: "is_migrated");

            migrationBuilder.CreateIndex(
                name: "IX_grade_separated_junction_versions_is_removed",
                schema: "integration_road_v1",
                table: "grade_separated_junction_versions",
                column: "is_removed");

            migrationBuilder.CreateIndex(
                name: "IX_grade_separated_junction_versions_lower_road_segment_id",
                schema: "integration_road_v1",
                table: "grade_separated_junction_versions",
                column: "lower_road_segment_id");

            migrationBuilder.CreateIndex(
                name: "IX_grade_separated_junction_versions_type_id",
                schema: "integration_road_v1",
                table: "grade_separated_junction_versions",
                column: "type_id");

            migrationBuilder.CreateIndex(
                name: "IX_grade_separated_junction_versions_upper_road_segment_id",
                schema: "integration_road_v1",
                table: "grade_separated_junction_versions",
                column: "upper_road_segment_id");

            migrationBuilder.CreateIndex(
                name: "IX_grade_separated_junction_versions_version_timestamp",
                schema: "integration_road_v1",
                table: "grade_separated_junction_versions",
                column: "version_timestamp");

            migrationBuilder.CreateIndex(
                name: "IX_road_node_versions_geometry",
                schema: "integration_road_v1",
                table: "road_node_versions",
                column: "geometry")
                .Annotation("Npgsql:IndexMethod", "GIST");

            migrationBuilder.CreateIndex(
                name: "IX_road_node_versions_id",
                schema: "integration_road_v1",
                table: "road_node_versions",
                column: "id");

            migrationBuilder.CreateIndex(
                name: "IX_road_node_versions_is_migrated",
                schema: "integration_road_v1",
                table: "road_node_versions",
                column: "is_migrated");

            migrationBuilder.CreateIndex(
                name: "IX_road_node_versions_is_removed",
                schema: "integration_road_v1",
                table: "road_node_versions",
                column: "is_removed");

            migrationBuilder.CreateIndex(
                name: "IX_road_node_versions_type_id",
                schema: "integration_road_v1",
                table: "road_node_versions",
                column: "type_id");

            migrationBuilder.CreateIndex(
                name: "IX_road_node_versions_version_timestamp",
                schema: "integration_road_v1",
                table: "road_node_versions",
                column: "version_timestamp");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_european_road_attribute_versions_id",
                schema: "integration_road_v1",
                table: "road_segment_european_road_attribute_versions",
                column: "id");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_european_road_attribute_versions_is_removed",
                schema: "integration_road_v1",
                table: "road_segment_european_road_attribute_versions",
                column: "is_removed");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_european_road_attribute_versions_number",
                schema: "integration_road_v1",
                table: "road_segment_european_road_attribute_versions",
                column: "number");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_european_road_attribute_versions_position_road~",
                schema: "integration_road_v1",
                table: "road_segment_european_road_attribute_versions",
                columns: new[] { "position", "road_segment_id" });

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_european_road_attribute_versions_version_times~",
                schema: "integration_road_v1",
                table: "road_segment_european_road_attribute_versions",
                column: "version_timestamp");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_lane_attribute_versions_direction_id",
                schema: "integration_road_v1",
                table: "road_segment_lane_attribute_versions",
                column: "direction_id");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_lane_attribute_versions_id",
                schema: "integration_road_v1",
                table: "road_segment_lane_attribute_versions",
                column: "id");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_lane_attribute_versions_is_removed",
                schema: "integration_road_v1",
                table: "road_segment_lane_attribute_versions",
                column: "is_removed");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_lane_attribute_versions_position_road_segment_~",
                schema: "integration_road_v1",
                table: "road_segment_lane_attribute_versions",
                columns: new[] { "position", "road_segment_id" });

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_lane_attribute_versions_version_timestamp",
                schema: "integration_road_v1",
                table: "road_segment_lane_attribute_versions",
                column: "version_timestamp");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_national_road_attribute_versions_id",
                schema: "integration_road_v1",
                table: "road_segment_national_road_attribute_versions",
                column: "id");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_national_road_attribute_versions_is_removed",
                schema: "integration_road_v1",
                table: "road_segment_national_road_attribute_versions",
                column: "is_removed");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_national_road_attribute_versions_number",
                schema: "integration_road_v1",
                table: "road_segment_national_road_attribute_versions",
                column: "number");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_national_road_attribute_versions_position_road~",
                schema: "integration_road_v1",
                table: "road_segment_national_road_attribute_versions",
                columns: new[] { "position", "road_segment_id" });

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_national_road_attribute_versions_version_times~",
                schema: "integration_road_v1",
                table: "road_segment_national_road_attribute_versions",
                column: "version_timestamp");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_numbered_road_attribute_versions_direction_id",
                schema: "integration_road_v1",
                table: "road_segment_numbered_road_attribute_versions",
                column: "direction_id");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_numbered_road_attribute_versions_id",
                schema: "integration_road_v1",
                table: "road_segment_numbered_road_attribute_versions",
                column: "id");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_numbered_road_attribute_versions_is_removed",
                schema: "integration_road_v1",
                table: "road_segment_numbered_road_attribute_versions",
                column: "is_removed");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_numbered_road_attribute_versions_number",
                schema: "integration_road_v1",
                table: "road_segment_numbered_road_attribute_versions",
                column: "number");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_numbered_road_attribute_versions_position_road~",
                schema: "integration_road_v1",
                table: "road_segment_numbered_road_attribute_versions",
                columns: new[] { "position", "road_segment_id" });

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_numbered_road_attribute_versions_version_times~",
                schema: "integration_road_v1",
                table: "road_segment_numbered_road_attribute_versions",
                column: "version_timestamp");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_surface_attribute_versions_id",
                schema: "integration_road_v1",
                table: "road_segment_surface_attribute_versions",
                column: "id");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_surface_attribute_versions_is_removed",
                schema: "integration_road_v1",
                table: "road_segment_surface_attribute_versions",
                column: "is_removed");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_surface_attribute_versions_position_road_segme~",
                schema: "integration_road_v1",
                table: "road_segment_surface_attribute_versions",
                columns: new[] { "position", "road_segment_id" });

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_surface_attribute_versions_type_id",
                schema: "integration_road_v1",
                table: "road_segment_surface_attribute_versions",
                column: "type_id");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_surface_attribute_versions_version_timestamp",
                schema: "integration_road_v1",
                table: "road_segment_surface_attribute_versions",
                column: "version_timestamp");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_versions_category_id",
                schema: "integration_road_v1",
                table: "road_segment_versions",
                column: "category_id");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_versions_end_node_id",
                schema: "integration_road_v1",
                table: "road_segment_versions",
                column: "end_node_id");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_versions_geometry",
                schema: "integration_road_v1",
                table: "road_segment_versions",
                column: "geometry")
                .Annotation("Npgsql:IndexMethod", "GIST");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_versions_id",
                schema: "integration_road_v1",
                table: "road_segment_versions",
                column: "id");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_versions_is_migrated",
                schema: "integration_road_v1",
                table: "road_segment_versions",
                column: "is_migrated");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_versions_is_removed",
                schema: "integration_road_v1",
                table: "road_segment_versions",
                column: "is_removed");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_versions_left_side_street_name_id",
                schema: "integration_road_v1",
                table: "road_segment_versions",
                column: "left_side_street_name_id");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_versions_maintainer_id",
                schema: "integration_road_v1",
                table: "road_segment_versions",
                column: "maintainer_id");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_versions_method_id",
                schema: "integration_road_v1",
                table: "road_segment_versions",
                column: "method_id");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_versions_morphology_id",
                schema: "integration_road_v1",
                table: "road_segment_versions",
                column: "morphology_id");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_versions_right_side_street_name_id",
                schema: "integration_road_v1",
                table: "road_segment_versions",
                column: "right_side_street_name_id");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_versions_start_node_id",
                schema: "integration_road_v1",
                table: "road_segment_versions",
                column: "start_node_id");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_versions_status_id",
                schema: "integration_road_v1",
                table: "road_segment_versions",
                column: "status_id");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_versions_version_timestamp",
                schema: "integration_road_v1",
                table: "road_segment_versions",
                column: "version_timestamp");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_width_attribute_versions_id",
                schema: "integration_road_v1",
                table: "road_segment_width_attribute_versions",
                column: "id");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_width_attribute_versions_is_removed",
                schema: "integration_road_v1",
                table: "road_segment_width_attribute_versions",
                column: "is_removed");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_width_attribute_versions_position_road_segment~",
                schema: "integration_road_v1",
                table: "road_segment_width_attribute_versions",
                columns: new[] { "position", "road_segment_id" });

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_width_attribute_versions_version_timestamp",
                schema: "integration_road_v1",
                table: "road_segment_width_attribute_versions",
                column: "version_timestamp");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_width_attribute_versions_width",
                schema: "integration_road_v1",
                table: "road_segment_width_attribute_versions",
                column: "width");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "grade_separated_junction_versions",
                schema: "integration_road_v1");

            migrationBuilder.DropTable(
                name: "road_node_versions",
                schema: "integration_road_v1");

            migrationBuilder.DropTable(
                name: "road_segment_european_road_attribute_versions",
                schema: "integration_road_v1");

            migrationBuilder.DropTable(
                name: "road_segment_lane_attribute_versions",
                schema: "integration_road_v1");

            migrationBuilder.DropTable(
                name: "road_segment_national_road_attribute_versions",
                schema: "integration_road_v1");

            migrationBuilder.DropTable(
                name: "road_segment_numbered_road_attribute_versions",
                schema: "integration_road_v1");

            migrationBuilder.DropTable(
                name: "road_segment_surface_attribute_versions",
                schema: "integration_road_v1");

            migrationBuilder.DropTable(
                name: "road_segment_width_attribute_versions",
                schema: "integration_road_v1");

            migrationBuilder.DropTable(
                name: "road_segment_versions",
                schema: "integration_road_v1");
        }
    }
}
