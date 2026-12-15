namespace RoadRegistry.IntegrationV2.Schema.Records;

using System.Collections.Generic;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

// A road segment with everything that hangs under it. Loaded and written as a whole, so a change to one of the lists is
// all a projection has to make: what leaves a list is deleted, what joins it is inserted.
public class RoadSegmentRecord : BoundedIntegrationRecord
{
    public required int Id { get; set; }

    // Whether the road segment is ingewonnen. The values of one that is not are mapped from V1, with null where V2 has
    // no equivalent, and it has no traffic directions.
    public bool IsV2 { get; set; }

    public int? StatusId { get; set; }
    public string? StatusLabel { get; set; }
    public int? MethodId { get; set; }
    public string? MethodLabel { get; set; }

    // Only a road segment that is part of the network has road nodes.
    public int? StartNodeId { get; set; }
    public int? EndNodeId { get; set; }

    public List<RoadSegmentMorphologyRecord> Morphologies { get; } = [];
    public List<RoadSegmentCategoryRecord> Categories { get; } = [];
    public List<RoadSegmentAccessRestrictionRecord> AccessRestrictions { get; } = [];
    public List<RoadSegmentSurfaceRecord> Surfaces { get; } = [];
    public List<RoadSegmentStreetNameRecord> StreetNames { get; } = [];
    public List<RoadSegmentMaintainerRecord> Maintainers { get; } = [];
    public List<RoadSegmentTrafficDirectionRecord> TrafficDirections { get; } = [];
    public List<RoadSegmentEuropeanRoadRecord> EuropeanRoads { get; } = [];
    public List<RoadSegmentNationalRoadRecord> NationalRoads { get; } = [];
}

public class RoadSegmentRecordConfiguration : IEntityTypeConfiguration<RoadSegmentRecord>
{
    public void Configure(EntityTypeBuilder<RoadSegmentRecord> b)
    {
        b.ConfigureIntegrationRecord("road_segment_latest_items_v2");
        b.HasKey(x => x.Id);

        b.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        b.Property(x => x.IsV2).HasColumnName("is_v2");
        b.Property(x => x.StatusId).HasColumnName("status_id");
        b.Property(x => x.StatusLabel).HasColumnName("status_label");
        b.Property(x => x.MethodId).HasColumnName("method_id");
        b.Property(x => x.MethodLabel).HasColumnName("method_label");
        b.Property(x => x.StartNodeId).HasColumnName("start_node_id");
        b.Property(x => x.EndNodeId).HasColumnName("end_node_id");
        b.ConfigureGeometry();

        b.HasMany(x => x.Morphologies).WithOne().HasForeignKey(x => x.RoadSegmentId);
        b.HasMany(x => x.Categories).WithOne().HasForeignKey(x => x.RoadSegmentId);
        b.HasMany(x => x.AccessRestrictions).WithOne().HasForeignKey(x => x.RoadSegmentId);
        b.HasMany(x => x.Surfaces).WithOne().HasForeignKey(x => x.RoadSegmentId);
        b.HasMany(x => x.StreetNames).WithOne().HasForeignKey(x => x.RoadSegmentId);
        b.HasMany(x => x.Maintainers).WithOne().HasForeignKey(x => x.RoadSegmentId);
        b.HasMany(x => x.TrafficDirections).WithOne().HasForeignKey(x => x.RoadSegmentId);
        b.HasMany(x => x.EuropeanRoads).WithOne().HasForeignKey(x => x.RoadSegmentId);
        b.HasMany(x => x.NationalRoads).WithOne().HasForeignKey(x => x.RoadSegmentId);

        b.HasIndex(x => x.StatusId);
        b.HasIndex(x => x.MethodId);
        b.HasIndex(x => x.StartNodeId);
        b.HasIndex(x => x.EndNodeId);
    }
}
