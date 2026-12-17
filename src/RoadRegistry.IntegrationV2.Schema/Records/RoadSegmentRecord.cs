namespace RoadRegistry.IntegrationV2.Schema.Records;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

public class RoadSegmentRecord : BoundedIntegrationRecord
{
    public required int Id { get; set; }

    public int StatusId { get; set; }
    public string StatusLabel { get; set; } = null!;
    public int MethodId { get; set; }
    public string MethodLabel { get; set; } = null!;

    // Only a road segment that is part of the network has road nodes.
    public int? StartNodeId { get; set; }
    public int? EndNodeId { get; set; }

    public RoadSegmentDynamicAttributes DynamicAttributes { get; set; } = new();
}

public class RoadSegmentRecordConfiguration : IEntityTypeConfiguration<RoadSegmentRecord>
{
    public void Configure(EntityTypeBuilder<RoadSegmentRecord> b)
    {
        b.ConfigureIntegrationRecord("road_segment_latest_items");
        b.HasKey(x => x.Id);

        b.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        b.Property(x => x.StatusId).HasColumnName("status_id");
        b.Property(x => x.StatusLabel).HasColumnName("status_label");
        b.Property(x => x.MethodId).HasColumnName("method_id");
        b.Property(x => x.MethodLabel).HasColumnName("method_label");
        b.Property(x => x.StartNodeId).HasColumnName("start_node_id");
        b.Property(x => x.EndNodeId).HasColumnName("end_node_id");
        b.Property(x => x.DynamicAttributes)
            .HasColumnName("dynamic_attributes")
            .HasColumnType("jsonb")
            .HasConversion(x => x.ToJson(), x => RoadSegmentDynamicAttributes.FromJson(x));
        b.ConfigureGeometry();

        b.HasIndex(x => x.StatusId);
        b.HasIndex(x => x.MethodId);
        b.HasIndex(x => x.StartNodeId);
        b.HasIndex(x => x.EndNodeId);
    }
}
