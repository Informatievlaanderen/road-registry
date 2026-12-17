using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NetTopologySuite.Geometries;

#nullable disable

namespace RoadRegistry.IntegrationV1.Schema.Migrations
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "integration_road_v1");

            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:PostgresExtension:postgis", ",,");

            migrationBuilder.CreateTable(
                name: "grade_separated_junction_latest_items",
                schema: "integration_road_v1",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    lower_road_segment_id = table.Column<int>(type: "integer", nullable: false),
                    upper_road_segment_id = table.Column<int>(type: "integer", nullable: false),
                    type_id = table.Column<int>(type: "integer", nullable: false),
                    type_label = table.Column<string>(type: "text", nullable: false),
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
                name: "migrated_object",
                schema: "integration_road_v1",
                columns: table => new
                {
                    object_type = table.Column<string>(type: "text", nullable: false),
                    id = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_migrated_object", x => new { x.object_type, x.id });
                });

            migrationBuilder.CreateTable(
                name: "ProjectionStates",
                schema: "integration_road_v1",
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
                schema: "integration_road_v1",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    type_id = table.Column<int>(type: "integer", nullable: false),
                    type_label = table.Column<string>(type: "text", nullable: false),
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
                    bounding_box_minimum_y = table.Column<double>(type: "double precision", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_road_node_latest_items", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "road_segment_latest_items",
                schema: "integration_road_v1",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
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
                    right_side_street_name_id = table.Column<int>(type: "integer", nullable: true),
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
                    bounding_box_minimum_y = table.Column<double>(type: "double precision", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_road_segment_latest_items", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "road_segment_european_road_attribute_latest_items",
                schema: "integration_road_v1",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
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
                    table.PrimaryKey("PK_road_segment_european_road_attribute_latest_items", x => x.id);
                    table.ForeignKey(
                        name: "FK_road_segment_european_road_attribute_latest_items_road_segm~",
                        column: x => x.road_segment_id,
                        principalSchema: "integration_road_v1",
                        principalTable: "road_segment_latest_items",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "road_segment_lane_attribute_latest_items",
                schema: "integration_road_v1",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    count = table.Column<int>(type: "integer", nullable: false),
                    direction_id = table.Column<int>(type: "integer", nullable: false),
                    direction_label = table.Column<string>(type: "text", nullable: false),
                    is_removed = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    organization_id = table.Column<string>(type: "text", nullable: true),
                    version_as_string = table.Column<string>(type: "text", nullable: false),
                    version_timestamp = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_on_as_string = table.Column<string>(type: "text", nullable: false),
                    created_on_timestamp = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    road_segment_id = table.Column<int>(type: "integer", nullable: false),
                    as_of_geometry_version = table.Column<int>(type: "integer", nullable: false),
                    from_position = table.Column<double>(type: "double precision", nullable: false),
                    to_position = table.Column<double>(type: "double precision", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_road_segment_lane_attribute_latest_items", x => x.id);
                    table.ForeignKey(
                        name: "FK_road_segment_lane_attribute_latest_items_road_segment_lates~",
                        column: x => x.road_segment_id,
                        principalSchema: "integration_road_v1",
                        principalTable: "road_segment_latest_items",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "road_segment_national_road_attribute_latest_items",
                schema: "integration_road_v1",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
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
                    table.PrimaryKey("PK_road_segment_national_road_attribute_latest_items", x => x.id);
                    table.ForeignKey(
                        name: "FK_road_segment_national_road_attribute_latest_items_road_segm~",
                        column: x => x.road_segment_id,
                        principalSchema: "integration_road_v1",
                        principalTable: "road_segment_latest_items",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "road_segment_numbered_road_attribute_latest_items",
                schema: "integration_road_v1",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    direction_id = table.Column<int>(type: "integer", nullable: false),
                    direction_label = table.Column<string>(type: "text", nullable: false),
                    sequence_number = table.Column<int>(type: "integer", nullable: false),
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
                    table.PrimaryKey("PK_road_segment_numbered_road_attribute_latest_items", x => x.id);
                    table.ForeignKey(
                        name: "FK_road_segment_numbered_road_attribute_latest_items_road_segm~",
                        column: x => x.road_segment_id,
                        principalSchema: "integration_road_v1",
                        principalTable: "road_segment_latest_items",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "road_segment_surface_attribute_latest_items",
                schema: "integration_road_v1",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    type_id = table.Column<int>(type: "integer", nullable: false),
                    type_label = table.Column<string>(type: "text", nullable: false),
                    is_removed = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    organization_id = table.Column<string>(type: "text", nullable: true),
                    version_as_string = table.Column<string>(type: "text", nullable: false),
                    version_timestamp = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_on_as_string = table.Column<string>(type: "text", nullable: false),
                    created_on_timestamp = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    road_segment_id = table.Column<int>(type: "integer", nullable: false),
                    as_of_geometry_version = table.Column<int>(type: "integer", nullable: false),
                    from_position = table.Column<double>(type: "double precision", nullable: false),
                    to_position = table.Column<double>(type: "double precision", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_road_segment_surface_attribute_latest_items", x => x.id);
                    table.ForeignKey(
                        name: "FK_road_segment_surface_attribute_latest_items_road_segment_la~",
                        column: x => x.road_segment_id,
                        principalSchema: "integration_road_v1",
                        principalTable: "road_segment_latest_items",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "road_segment_width_attribute_latest_items",
                schema: "integration_road_v1",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    width = table.Column<int>(type: "integer", nullable: false),
                    width_label = table.Column<string>(type: "text", nullable: false),
                    is_removed = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    organization_id = table.Column<string>(type: "text", nullable: true),
                    version_as_string = table.Column<string>(type: "text", nullable: false),
                    version_timestamp = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_on_as_string = table.Column<string>(type: "text", nullable: false),
                    created_on_timestamp = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    road_segment_id = table.Column<int>(type: "integer", nullable: false),
                    as_of_geometry_version = table.Column<int>(type: "integer", nullable: false),
                    from_position = table.Column<double>(type: "double precision", nullable: false),
                    to_position = table.Column<double>(type: "double precision", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_road_segment_width_attribute_latest_items", x => x.id);
                    table.ForeignKey(
                        name: "FK_road_segment_width_attribute_latest_items_road_segment_late~",
                        column: x => x.road_segment_id,
                        principalSchema: "integration_road_v1",
                        principalTable: "road_segment_latest_items",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_grade_separated_junction_latest_items_is_removed",
                schema: "integration_road_v1",
                table: "grade_separated_junction_latest_items",
                column: "is_removed");

            migrationBuilder.CreateIndex(
                name: "IX_grade_separated_junction_latest_items_lower_road_segment_id",
                schema: "integration_road_v1",
                table: "grade_separated_junction_latest_items",
                column: "lower_road_segment_id");

            migrationBuilder.CreateIndex(
                name: "IX_grade_separated_junction_latest_items_type_id",
                schema: "integration_road_v1",
                table: "grade_separated_junction_latest_items",
                column: "type_id");

            migrationBuilder.CreateIndex(
                name: "IX_grade_separated_junction_latest_items_upper_road_segment_id",
                schema: "integration_road_v1",
                table: "grade_separated_junction_latest_items",
                column: "upper_road_segment_id");

            migrationBuilder.CreateIndex(
                name: "IX_grade_separated_junction_latest_items_version_timestamp",
                schema: "integration_road_v1",
                table: "grade_separated_junction_latest_items",
                column: "version_timestamp");

            migrationBuilder.CreateIndex(
                name: "IX_road_node_latest_items_geometry",
                schema: "integration_road_v1",
                table: "road_node_latest_items",
                column: "geometry")
                .Annotation("Npgsql:IndexMethod", "GIST");

            migrationBuilder.CreateIndex(
                name: "IX_road_node_latest_items_is_removed",
                schema: "integration_road_v1",
                table: "road_node_latest_items",
                column: "is_removed");

            migrationBuilder.CreateIndex(
                name: "IX_road_node_latest_items_type_id",
                schema: "integration_road_v1",
                table: "road_node_latest_items",
                column: "type_id");

            migrationBuilder.CreateIndex(
                name: "IX_road_node_latest_items_version_timestamp",
                schema: "integration_road_v1",
                table: "road_node_latest_items",
                column: "version_timestamp");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_european_road_attribute_latest_items_is_removed",
                schema: "integration_road_v1",
                table: "road_segment_european_road_attribute_latest_items",
                column: "is_removed");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_european_road_attribute_latest_items_number",
                schema: "integration_road_v1",
                table: "road_segment_european_road_attribute_latest_items",
                column: "number");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_european_road_attribute_latest_items_road_segm~",
                schema: "integration_road_v1",
                table: "road_segment_european_road_attribute_latest_items",
                column: "road_segment_id");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_european_road_attribute_latest_items_version_t~",
                schema: "integration_road_v1",
                table: "road_segment_european_road_attribute_latest_items",
                column: "version_timestamp");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_lane_attribute_latest_items_direction_id",
                schema: "integration_road_v1",
                table: "road_segment_lane_attribute_latest_items",
                column: "direction_id");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_lane_attribute_latest_items_is_removed",
                schema: "integration_road_v1",
                table: "road_segment_lane_attribute_latest_items",
                column: "is_removed");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_lane_attribute_latest_items_road_segment_id",
                schema: "integration_road_v1",
                table: "road_segment_lane_attribute_latest_items",
                column: "road_segment_id");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_lane_attribute_latest_items_version_timestamp",
                schema: "integration_road_v1",
                table: "road_segment_lane_attribute_latest_items",
                column: "version_timestamp");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_latest_items_category_id",
                schema: "integration_road_v1",
                table: "road_segment_latest_items",
                column: "category_id");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_latest_items_end_node_id",
                schema: "integration_road_v1",
                table: "road_segment_latest_items",
                column: "end_node_id");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_latest_items_geometry",
                schema: "integration_road_v1",
                table: "road_segment_latest_items",
                column: "geometry")
                .Annotation("Npgsql:IndexMethod", "GIST");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_latest_items_is_removed",
                schema: "integration_road_v1",
                table: "road_segment_latest_items",
                column: "is_removed");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_latest_items_left_side_street_name_id",
                schema: "integration_road_v1",
                table: "road_segment_latest_items",
                column: "left_side_street_name_id");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_latest_items_maintainer_id",
                schema: "integration_road_v1",
                table: "road_segment_latest_items",
                column: "maintainer_id");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_latest_items_method_id",
                schema: "integration_road_v1",
                table: "road_segment_latest_items",
                column: "method_id");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_latest_items_morphology_id",
                schema: "integration_road_v1",
                table: "road_segment_latest_items",
                column: "morphology_id");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_latest_items_right_side_street_name_id",
                schema: "integration_road_v1",
                table: "road_segment_latest_items",
                column: "right_side_street_name_id");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_latest_items_start_node_id",
                schema: "integration_road_v1",
                table: "road_segment_latest_items",
                column: "start_node_id");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_latest_items_status_id",
                schema: "integration_road_v1",
                table: "road_segment_latest_items",
                column: "status_id");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_latest_items_version_timestamp",
                schema: "integration_road_v1",
                table: "road_segment_latest_items",
                column: "version_timestamp");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_national_road_attribute_latest_items_is_removed",
                schema: "integration_road_v1",
                table: "road_segment_national_road_attribute_latest_items",
                column: "is_removed");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_national_road_attribute_latest_items_number",
                schema: "integration_road_v1",
                table: "road_segment_national_road_attribute_latest_items",
                column: "number");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_national_road_attribute_latest_items_road_segm~",
                schema: "integration_road_v1",
                table: "road_segment_national_road_attribute_latest_items",
                column: "road_segment_id");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_national_road_attribute_latest_items_version_t~",
                schema: "integration_road_v1",
                table: "road_segment_national_road_attribute_latest_items",
                column: "version_timestamp");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_numbered_road_attribute_latest_items_direction~",
                schema: "integration_road_v1",
                table: "road_segment_numbered_road_attribute_latest_items",
                column: "direction_id");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_numbered_road_attribute_latest_items_is_removed",
                schema: "integration_road_v1",
                table: "road_segment_numbered_road_attribute_latest_items",
                column: "is_removed");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_numbered_road_attribute_latest_items_number",
                schema: "integration_road_v1",
                table: "road_segment_numbered_road_attribute_latest_items",
                column: "number");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_numbered_road_attribute_latest_items_road_segm~",
                schema: "integration_road_v1",
                table: "road_segment_numbered_road_attribute_latest_items",
                column: "road_segment_id");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_numbered_road_attribute_latest_items_version_t~",
                schema: "integration_road_v1",
                table: "road_segment_numbered_road_attribute_latest_items",
                column: "version_timestamp");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_surface_attribute_latest_items_is_removed",
                schema: "integration_road_v1",
                table: "road_segment_surface_attribute_latest_items",
                column: "is_removed");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_surface_attribute_latest_items_road_segment_id",
                schema: "integration_road_v1",
                table: "road_segment_surface_attribute_latest_items",
                column: "road_segment_id");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_surface_attribute_latest_items_type_id",
                schema: "integration_road_v1",
                table: "road_segment_surface_attribute_latest_items",
                column: "type_id");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_surface_attribute_latest_items_version_timesta~",
                schema: "integration_road_v1",
                table: "road_segment_surface_attribute_latest_items",
                column: "version_timestamp");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_width_attribute_latest_items_is_removed",
                schema: "integration_road_v1",
                table: "road_segment_width_attribute_latest_items",
                column: "is_removed");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_width_attribute_latest_items_road_segment_id",
                schema: "integration_road_v1",
                table: "road_segment_width_attribute_latest_items",
                column: "road_segment_id");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_width_attribute_latest_items_version_timestamp",
                schema: "integration_road_v1",
                table: "road_segment_width_attribute_latest_items",
                column: "version_timestamp");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_width_attribute_latest_items_width",
                schema: "integration_road_v1",
                table: "road_segment_width_attribute_latest_items",
                column: "width");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "grade_separated_junction_latest_items",
                schema: "integration_road_v1");

            migrationBuilder.DropTable(
                name: "migrated_object",
                schema: "integration_road_v1");

            migrationBuilder.DropTable(
                name: "ProjectionStates",
                schema: "integration_road_v1");

            migrationBuilder.DropTable(
                name: "road_node_latest_items",
                schema: "integration_road_v1");

            migrationBuilder.DropTable(
                name: "road_segment_european_road_attribute_latest_items",
                schema: "integration_road_v1");

            migrationBuilder.DropTable(
                name: "road_segment_lane_attribute_latest_items",
                schema: "integration_road_v1");

            migrationBuilder.DropTable(
                name: "road_segment_national_road_attribute_latest_items",
                schema: "integration_road_v1");

            migrationBuilder.DropTable(
                name: "road_segment_numbered_road_attribute_latest_items",
                schema: "integration_road_v1");

            migrationBuilder.DropTable(
                name: "road_segment_surface_attribute_latest_items",
                schema: "integration_road_v1");

            migrationBuilder.DropTable(
                name: "road_segment_width_attribute_latest_items",
                schema: "integration_road_v1");

            migrationBuilder.DropTable(
                name: "road_segment_latest_items",
                schema: "integration_road_v1");
        }
    }
}
