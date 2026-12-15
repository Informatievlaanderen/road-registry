using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NetTopologySuite.Geometries;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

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
                name: "integration_road");

            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:PostgresExtension:postgis", ",,");

            migrationBuilder.CreateTable(
                name: "grade_junction_latest_items_v2",
                schema: "integration_road",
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
                    table.PrimaryKey("PK_grade_junction_latest_items_v2", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "grade_separated_junction_latest_items_v2",
                schema: "integration_road",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    is_v2 = table.Column<bool>(type: "boolean", nullable: false),
                    lower_road_segment_id = table.Column<int>(type: "integer", nullable: false),
                    upper_road_segment_id = table.Column<int>(type: "integer", nullable: false),
                    type_id = table.Column<int>(type: "integer", nullable: true),
                    type_label = table.Column<string>(type: "text", nullable: true),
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
                    table.PrimaryKey("PK_grade_separated_junction_latest_items_v2", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "organization_latest_items_v2",
                schema: "integration_road",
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
                    table.PrimaryKey("PK_organization_latest_items_v2", x => x.code);
                });

            migrationBuilder.CreateTable(
                name: "ProjectionStatesV2",
                schema: "integration_road",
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
                    table.PrimaryKey("PK_ProjectionStatesV2", x => x.Name);
                });

            migrationBuilder.CreateTable(
                name: "road_node_latest_items_v2",
                schema: "integration_road",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    is_v2 = table.Column<bool>(type: "boolean", nullable: false),
                    type_id = table.Column<int>(type: "integer", nullable: true),
                    type_label = table.Column<string>(type: "text", nullable: true),
                    grensknoop = table.Column<bool>(type: "boolean", nullable: true),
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
                    table.PrimaryKey("PK_road_node_latest_items_v2", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "road_segment_latest_items_v2",
                schema: "integration_road",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    is_v2 = table.Column<bool>(type: "boolean", nullable: false),
                    status_id = table.Column<int>(type: "integer", nullable: true),
                    status_label = table.Column<string>(type: "text", nullable: true),
                    method_id = table.Column<int>(type: "integer", nullable: true),
                    method_label = table.Column<string>(type: "text", nullable: true),
                    start_node_id = table.Column<int>(type: "integer", nullable: true),
                    end_node_id = table.Column<int>(type: "integer", nullable: true),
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
                    table.PrimaryKey("PK_road_segment_latest_items_v2", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "road_segment_access_restriction_attribute_latest_items_v2",
                schema: "integration_road",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    access_restriction_id = table.Column<int>(type: "integer", nullable: true),
                    access_restriction_label = table.Column<string>(type: "text", nullable: true),
                    road_segment_id = table.Column<int>(type: "integer", nullable: false),
                    from_position = table.Column<double>(type: "double precision", nullable: false),
                    to_position = table.Column<double>(type: "double precision", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_road_segment_access_restriction_attribute_latest_items_v2", x => x.id);
                    table.ForeignKey(
                        name: "FK_road_segment_access_restriction_attribute_latest_items_v2_r~",
                        column: x => x.road_segment_id,
                        principalSchema: "integration_road",
                        principalTable: "road_segment_latest_items_v2",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "road_segment_category_attribute_latest_items_v2",
                schema: "integration_road",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    category_id = table.Column<string>(type: "text", nullable: true),
                    category_label = table.Column<string>(type: "text", nullable: true),
                    road_segment_id = table.Column<int>(type: "integer", nullable: false),
                    from_position = table.Column<double>(type: "double precision", nullable: false),
                    to_position = table.Column<double>(type: "double precision", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_road_segment_category_attribute_latest_items_v2", x => x.id);
                    table.ForeignKey(
                        name: "FK_road_segment_category_attribute_latest_items_v2_road_segmen~",
                        column: x => x.road_segment_id,
                        principalSchema: "integration_road",
                        principalTable: "road_segment_latest_items_v2",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "road_segment_european_road_attribute_latest_items_v2",
                schema: "integration_road",
                columns: table => new
                {
                    road_segment_id = table.Column<int>(type: "integer", nullable: false),
                    number = table.Column<string>(type: "text", nullable: false),
                    is_removed = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    organization_id = table.Column<string>(type: "text", nullable: true),
                    version_as_string = table.Column<string>(type: "text", nullable: false),
                    version_timestamp = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_on_as_string = table.Column<string>(type: "text", nullable: false),
                    created_on_timestamp = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_road_segment_european_road_attribute_latest_items_v2", x => new { x.road_segment_id, x.number });
                    table.ForeignKey(
                        name: "FK_road_segment_european_road_attribute_latest_items_v2_road_s~",
                        column: x => x.road_segment_id,
                        principalSchema: "integration_road",
                        principalTable: "road_segment_latest_items_v2",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "road_segment_maintainer_attribute_latest_items_v2",
                schema: "integration_road",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    side_id = table.Column<int>(type: "integer", nullable: false),
                    side_label = table.Column<string>(type: "text", nullable: false),
                    maintainer_id = table.Column<string>(type: "text", nullable: false),
                    road_segment_id = table.Column<int>(type: "integer", nullable: false),
                    from_position = table.Column<double>(type: "double precision", nullable: false),
                    to_position = table.Column<double>(type: "double precision", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_road_segment_maintainer_attribute_latest_items_v2", x => x.id);
                    table.ForeignKey(
                        name: "FK_road_segment_maintainer_attribute_latest_items_v2_road_segm~",
                        column: x => x.road_segment_id,
                        principalSchema: "integration_road",
                        principalTable: "road_segment_latest_items_v2",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "road_segment_morphology_attribute_latest_items_v2",
                schema: "integration_road",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    morphology_id = table.Column<int>(type: "integer", nullable: true),
                    morphology_label = table.Column<string>(type: "text", nullable: true),
                    road_segment_id = table.Column<int>(type: "integer", nullable: false),
                    from_position = table.Column<double>(type: "double precision", nullable: false),
                    to_position = table.Column<double>(type: "double precision", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_road_segment_morphology_attribute_latest_items_v2", x => x.id);
                    table.ForeignKey(
                        name: "FK_road_segment_morphology_attribute_latest_items_v2_road_segm~",
                        column: x => x.road_segment_id,
                        principalSchema: "integration_road",
                        principalTable: "road_segment_latest_items_v2",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "road_segment_national_road_attribute_latest_items_v2",
                schema: "integration_road",
                columns: table => new
                {
                    road_segment_id = table.Column<int>(type: "integer", nullable: false),
                    number = table.Column<string>(type: "text", nullable: false),
                    is_removed = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    organization_id = table.Column<string>(type: "text", nullable: true),
                    version_as_string = table.Column<string>(type: "text", nullable: false),
                    version_timestamp = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_on_as_string = table.Column<string>(type: "text", nullable: false),
                    created_on_timestamp = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_road_segment_national_road_attribute_latest_items_v2", x => new { x.road_segment_id, x.number });
                    table.ForeignKey(
                        name: "FK_road_segment_national_road_attribute_latest_items_v2_road_s~",
                        column: x => x.road_segment_id,
                        principalSchema: "integration_road",
                        principalTable: "road_segment_latest_items_v2",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "road_segment_street_name_attribute_latest_items_v2",
                schema: "integration_road",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    side_id = table.Column<int>(type: "integer", nullable: false),
                    side_label = table.Column<string>(type: "text", nullable: false),
                    street_name_id = table.Column<int>(type: "integer", nullable: false),
                    road_segment_id = table.Column<int>(type: "integer", nullable: false),
                    from_position = table.Column<double>(type: "double precision", nullable: false),
                    to_position = table.Column<double>(type: "double precision", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_road_segment_street_name_attribute_latest_items_v2", x => x.id);
                    table.ForeignKey(
                        name: "FK_road_segment_street_name_attribute_latest_items_v2_road_seg~",
                        column: x => x.road_segment_id,
                        principalSchema: "integration_road",
                        principalTable: "road_segment_latest_items_v2",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "road_segment_surface_attribute_latest_items_v2",
                schema: "integration_road",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    surface_type_id = table.Column<int>(type: "integer", nullable: true),
                    surface_type_label = table.Column<string>(type: "text", nullable: true),
                    road_segment_id = table.Column<int>(type: "integer", nullable: false),
                    from_position = table.Column<double>(type: "double precision", nullable: false),
                    to_position = table.Column<double>(type: "double precision", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_road_segment_surface_attribute_latest_items_v2", x => x.id);
                    table.ForeignKey(
                        name: "FK_road_segment_surface_attribute_latest_items_v2_road_segment~",
                        column: x => x.road_segment_id,
                        principalSchema: "integration_road",
                        principalTable: "road_segment_latest_items_v2",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "road_segment_traffic_direction_attribute_latest_items_v2",
                schema: "integration_road",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    traffic_type = table.Column<string>(type: "text", nullable: false),
                    direction_id = table.Column<int>(type: "integer", nullable: true),
                    direction_label = table.Column<string>(type: "text", nullable: true),
                    road_segment_id = table.Column<int>(type: "integer", nullable: false),
                    from_position = table.Column<double>(type: "double precision", nullable: false),
                    to_position = table.Column<double>(type: "double precision", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_road_segment_traffic_direction_attribute_latest_items_v2", x => x.id);
                    table.ForeignKey(
                        name: "FK_road_segment_traffic_direction_attribute_latest_items_v2_ro~",
                        column: x => x.road_segment_id,
                        principalSchema: "integration_road",
                        principalTable: "road_segment_latest_items_v2",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_grade_junction_latest_items_v2_geometry",
                schema: "integration_road",
                table: "grade_junction_latest_items_v2",
                column: "geometry")
                .Annotation("Npgsql:IndexMethod", "GIST");

            migrationBuilder.CreateIndex(
                name: "IX_grade_junction_latest_items_v2_is_removed",
                schema: "integration_road",
                table: "grade_junction_latest_items_v2",
                column: "is_removed");

            migrationBuilder.CreateIndex(
                name: "IX_grade_junction_latest_items_v2_road_segment_id_1",
                schema: "integration_road",
                table: "grade_junction_latest_items_v2",
                column: "road_segment_id_1");

            migrationBuilder.CreateIndex(
                name: "IX_grade_junction_latest_items_v2_road_segment_id_2",
                schema: "integration_road",
                table: "grade_junction_latest_items_v2",
                column: "road_segment_id_2");

            migrationBuilder.CreateIndex(
                name: "IX_grade_junction_latest_items_v2_version_timestamp",
                schema: "integration_road",
                table: "grade_junction_latest_items_v2",
                column: "version_timestamp");

            migrationBuilder.CreateIndex(
                name: "IX_grade_separated_junction_latest_items_v2_geometry",
                schema: "integration_road",
                table: "grade_separated_junction_latest_items_v2",
                column: "geometry")
                .Annotation("Npgsql:IndexMethod", "GIST");

            migrationBuilder.CreateIndex(
                name: "IX_grade_separated_junction_latest_items_v2_is_removed",
                schema: "integration_road",
                table: "grade_separated_junction_latest_items_v2",
                column: "is_removed");

            migrationBuilder.CreateIndex(
                name: "IX_grade_separated_junction_latest_items_v2_lower_road_segment~",
                schema: "integration_road",
                table: "grade_separated_junction_latest_items_v2",
                column: "lower_road_segment_id");

            migrationBuilder.CreateIndex(
                name: "IX_grade_separated_junction_latest_items_v2_type_id",
                schema: "integration_road",
                table: "grade_separated_junction_latest_items_v2",
                column: "type_id");

            migrationBuilder.CreateIndex(
                name: "IX_grade_separated_junction_latest_items_v2_upper_road_segment~",
                schema: "integration_road",
                table: "grade_separated_junction_latest_items_v2",
                column: "upper_road_segment_id");

            migrationBuilder.CreateIndex(
                name: "IX_grade_separated_junction_latest_items_v2_version_timestamp",
                schema: "integration_road",
                table: "grade_separated_junction_latest_items_v2",
                column: "version_timestamp");

            migrationBuilder.CreateIndex(
                name: "IX_organization_latest_items_v2_is_maintainer",
                schema: "integration_road",
                table: "organization_latest_items_v2",
                column: "is_maintainer");

            migrationBuilder.CreateIndex(
                name: "IX_organization_latest_items_v2_is_removed",
                schema: "integration_road",
                table: "organization_latest_items_v2",
                column: "is_removed");

            migrationBuilder.CreateIndex(
                name: "IX_organization_latest_items_v2_ovo_code",
                schema: "integration_road",
                table: "organization_latest_items_v2",
                column: "ovo_code");

            migrationBuilder.CreateIndex(
                name: "IX_organization_latest_items_v2_version_timestamp",
                schema: "integration_road",
                table: "organization_latest_items_v2",
                column: "version_timestamp");

            migrationBuilder.CreateIndex(
                name: "IX_road_node_latest_items_v2_geometry",
                schema: "integration_road",
                table: "road_node_latest_items_v2",
                column: "geometry")
                .Annotation("Npgsql:IndexMethod", "GIST");

            migrationBuilder.CreateIndex(
                name: "IX_road_node_latest_items_v2_is_removed",
                schema: "integration_road",
                table: "road_node_latest_items_v2",
                column: "is_removed");

            migrationBuilder.CreateIndex(
                name: "IX_road_node_latest_items_v2_type_id",
                schema: "integration_road",
                table: "road_node_latest_items_v2",
                column: "type_id");

            migrationBuilder.CreateIndex(
                name: "IX_road_node_latest_items_v2_version_timestamp",
                schema: "integration_road",
                table: "road_node_latest_items_v2",
                column: "version_timestamp");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_access_restriction_attribute_latest_items_v2_a~",
                schema: "integration_road",
                table: "road_segment_access_restriction_attribute_latest_items_v2",
                column: "access_restriction_id");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_access_restriction_attribute_latest_items_v2_r~",
                schema: "integration_road",
                table: "road_segment_access_restriction_attribute_latest_items_v2",
                column: "road_segment_id");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_category_attribute_latest_items_v2_category_id",
                schema: "integration_road",
                table: "road_segment_category_attribute_latest_items_v2",
                column: "category_id");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_category_attribute_latest_items_v2_road_segmen~",
                schema: "integration_road",
                table: "road_segment_category_attribute_latest_items_v2",
                column: "road_segment_id");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_european_road_attribute_latest_items_v2_is_rem~",
                schema: "integration_road",
                table: "road_segment_european_road_attribute_latest_items_v2",
                column: "is_removed");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_european_road_attribute_latest_items_v2_number",
                schema: "integration_road",
                table: "road_segment_european_road_attribute_latest_items_v2",
                column: "number");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_european_road_attribute_latest_items_v2_versio~",
                schema: "integration_road",
                table: "road_segment_european_road_attribute_latest_items_v2",
                column: "version_timestamp");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_latest_items_v2_end_node_id",
                schema: "integration_road",
                table: "road_segment_latest_items_v2",
                column: "end_node_id");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_latest_items_v2_geometry",
                schema: "integration_road",
                table: "road_segment_latest_items_v2",
                column: "geometry")
                .Annotation("Npgsql:IndexMethod", "GIST");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_latest_items_v2_is_removed",
                schema: "integration_road",
                table: "road_segment_latest_items_v2",
                column: "is_removed");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_latest_items_v2_method_id",
                schema: "integration_road",
                table: "road_segment_latest_items_v2",
                column: "method_id");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_latest_items_v2_start_node_id",
                schema: "integration_road",
                table: "road_segment_latest_items_v2",
                column: "start_node_id");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_latest_items_v2_status_id",
                schema: "integration_road",
                table: "road_segment_latest_items_v2",
                column: "status_id");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_latest_items_v2_version_timestamp",
                schema: "integration_road",
                table: "road_segment_latest_items_v2",
                column: "version_timestamp");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_maintainer_attribute_latest_items_v2_maintaine~",
                schema: "integration_road",
                table: "road_segment_maintainer_attribute_latest_items_v2",
                column: "maintainer_id");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_maintainer_attribute_latest_items_v2_road_segm~",
                schema: "integration_road",
                table: "road_segment_maintainer_attribute_latest_items_v2",
                column: "road_segment_id");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_morphology_attribute_latest_items_v2_morpholog~",
                schema: "integration_road",
                table: "road_segment_morphology_attribute_latest_items_v2",
                column: "morphology_id");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_morphology_attribute_latest_items_v2_road_segm~",
                schema: "integration_road",
                table: "road_segment_morphology_attribute_latest_items_v2",
                column: "road_segment_id");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_national_road_attribute_latest_items_v2_is_rem~",
                schema: "integration_road",
                table: "road_segment_national_road_attribute_latest_items_v2",
                column: "is_removed");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_national_road_attribute_latest_items_v2_number",
                schema: "integration_road",
                table: "road_segment_national_road_attribute_latest_items_v2",
                column: "number");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_national_road_attribute_latest_items_v2_versio~",
                schema: "integration_road",
                table: "road_segment_national_road_attribute_latest_items_v2",
                column: "version_timestamp");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_street_name_attribute_latest_items_v2_road_seg~",
                schema: "integration_road",
                table: "road_segment_street_name_attribute_latest_items_v2",
                column: "road_segment_id");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_street_name_attribute_latest_items_v2_street_n~",
                schema: "integration_road",
                table: "road_segment_street_name_attribute_latest_items_v2",
                column: "street_name_id");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_surface_attribute_latest_items_v2_road_segment~",
                schema: "integration_road",
                table: "road_segment_surface_attribute_latest_items_v2",
                column: "road_segment_id");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_surface_attribute_latest_items_v2_surface_type~",
                schema: "integration_road",
                table: "road_segment_surface_attribute_latest_items_v2",
                column: "surface_type_id");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_traffic_direction_attribute_latest_items_v2_ro~",
                schema: "integration_road",
                table: "road_segment_traffic_direction_attribute_latest_items_v2",
                column: "road_segment_id");

            migrationBuilder.CreateIndex(
                name: "IX_road_segment_traffic_direction_attribute_latest_items_v2_tr~",
                schema: "integration_road",
                table: "road_segment_traffic_direction_attribute_latest_items_v2",
                columns: new[] { "traffic_type", "direction_id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "grade_junction_latest_items_v2",
                schema: "integration_road");

            migrationBuilder.DropTable(
                name: "grade_separated_junction_latest_items_v2",
                schema: "integration_road");

            migrationBuilder.DropTable(
                name: "organization_latest_items_v2",
                schema: "integration_road");

            migrationBuilder.DropTable(
                name: "ProjectionStatesV2",
                schema: "integration_road");

            migrationBuilder.DropTable(
                name: "road_node_latest_items_v2",
                schema: "integration_road");

            migrationBuilder.DropTable(
                name: "road_segment_access_restriction_attribute_latest_items_v2",
                schema: "integration_road");

            migrationBuilder.DropTable(
                name: "road_segment_category_attribute_latest_items_v2",
                schema: "integration_road");

            migrationBuilder.DropTable(
                name: "road_segment_european_road_attribute_latest_items_v2",
                schema: "integration_road");

            migrationBuilder.DropTable(
                name: "road_segment_maintainer_attribute_latest_items_v2",
                schema: "integration_road");

            migrationBuilder.DropTable(
                name: "road_segment_morphology_attribute_latest_items_v2",
                schema: "integration_road");

            migrationBuilder.DropTable(
                name: "road_segment_national_road_attribute_latest_items_v2",
                schema: "integration_road");

            migrationBuilder.DropTable(
                name: "road_segment_street_name_attribute_latest_items_v2",
                schema: "integration_road");

            migrationBuilder.DropTable(
                name: "road_segment_surface_attribute_latest_items_v2",
                schema: "integration_road");

            migrationBuilder.DropTable(
                name: "road_segment_traffic_direction_attribute_latest_items_v2",
                schema: "integration_road");

            migrationBuilder.DropTable(
                name: "road_segment_latest_items_v2",
                schema: "integration_road");
        }
    }
}
