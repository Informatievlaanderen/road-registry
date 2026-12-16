namespace RoadRegistry.IntegrationV1.Schema.Records;

using System.Collections.Generic;
using BackOffice;
using IntegrationV2.Schema.Records;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

// A road segment with everything that hangs under it, loaded and written as a whole.
public class RoadSegmentRecord : BoundedIntegrationRecord
{
    public required int Id { get; set; }
    public int Version { get; set; }
    public int GeometryVersion { get; set; }

    // 0 is "no road node" in V1.
    public int StartNodeId { get; set; }
    public int EndNodeId { get; set; }

    public int StatusId { get; set; }
    public string StatusLabel { get; set; } = null!;
    public int MethodId { get; set; }
    public string MethodLabel { get; set; } = null!;
    public int MorphologyId { get; set; }
    public string MorphologyLabel { get; set; } = null!;
    public string CategoryId { get; set; } = null!;
    public string CategoryLabel { get; set; } = null!;
    public int AccessRestrictionId { get; set; }
    public string AccessRestrictionLabel { get; set; } = null!;
    public string MaintainerId { get; set; } = null!;
    public int? LeftSideStreetNameId { get; set; }
    public int? RightSideStreetNameId { get; set; }

    public List<RoadSegmentLaneRecord> Lanes { get; } = [];
    public List<RoadSegmentSurfaceRecord> Surfaces { get; } = [];
    public List<RoadSegmentWidthRecord> Widths { get; } = [];
    public List<RoadSegmentEuropeanRoadRecord> EuropeanRoads { get; } = [];
    public List<RoadSegmentNationalRoadRecord> NationalRoads { get; } = [];
    public List<RoadSegmentNumberedRoadRecord> NumberedRoads { get; } = [];
}

public class RoadSegmentRecordConfiguration : IEntityTypeConfiguration<RoadSegmentRecord>
{
    public void Configure(EntityTypeBuilder<RoadSegmentRecord> b)
    {
        b.ConfigureIntegrationRecord("road_segment_latest_items", WellKnownSchemas.IntegrationV1Schema);
        b.HasKey(x => x.Id);

        b.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        b.Property(x => x.Version).HasColumnName("version");
        b.Property(x => x.GeometryVersion).HasColumnName("geometry_version");
        b.Property(x => x.StartNodeId).HasColumnName("start_node_id");
        b.Property(x => x.EndNodeId).HasColumnName("end_node_id");
        b.Property(x => x.StatusId).HasColumnName("status_id");
        b.Property(x => x.StatusLabel).HasColumnName("status_label");
        b.Property(x => x.MethodId).HasColumnName("method_id");
        b.Property(x => x.MethodLabel).HasColumnName("method_label");
        b.Property(x => x.MorphologyId).HasColumnName("morphology_id");
        b.Property(x => x.MorphologyLabel).HasColumnName("morphology_label");
        b.Property(x => x.CategoryId).HasColumnName("category_id");
        b.Property(x => x.CategoryLabel).HasColumnName("category_label");
        b.Property(x => x.AccessRestrictionId).HasColumnName("access_restriction_id");
        b.Property(x => x.AccessRestrictionLabel).HasColumnName("access_restriction_label");
        b.Property(x => x.MaintainerId).HasColumnName("maintainer_id");
        b.Property(x => x.LeftSideStreetNameId).HasColumnName("left_side_street_name_id");
        b.Property(x => x.RightSideStreetNameId).HasColumnName("right_side_street_name_id");
        b.ConfigureGeometry(IntegrationRecordConfiguration.GeometryColumnTypeV1);

        b.HasMany(x => x.Lanes).WithOne().HasForeignKey(x => x.RoadSegmentId);
        b.HasMany(x => x.Surfaces).WithOne().HasForeignKey(x => x.RoadSegmentId);
        b.HasMany(x => x.Widths).WithOne().HasForeignKey(x => x.RoadSegmentId);
        b.HasMany(x => x.EuropeanRoads).WithOne().HasForeignKey(x => x.RoadSegmentId);
        b.HasMany(x => x.NationalRoads).WithOne().HasForeignKey(x => x.RoadSegmentId);
        b.HasMany(x => x.NumberedRoads).WithOne().HasForeignKey(x => x.RoadSegmentId);

        b.HasIndex(x => x.StartNodeId);
        b.HasIndex(x => x.EndNodeId);
        b.HasIndex(x => x.StatusId);
        b.HasIndex(x => x.MethodId);
        b.HasIndex(x => x.MorphologyId);
        b.HasIndex(x => x.CategoryId);
        b.HasIndex(x => x.MaintainerId);
        b.HasIndex(x => x.LeftSideStreetNameId);
        b.HasIndex(x => x.RightSideStreetNameId);
    }
}
