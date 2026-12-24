namespace RoadRegistry.IntegrationV2.Schema.Records;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

// What the current state and a version of a road segment have in common.
public abstract class RoadSegmentColumns : BoundedIntegrationRecord
{
    public required int Id { get; set; }

    public int StatusId { get; set; }
    public string StatusLabel { get; set; } = null!;

    // Only a road segment that is part of the network has road nodes.
    public int? StartNodeId { get; set; }
    public int? EndNodeId { get; set; }

    public RoadSegmentAttributesRecord Attributes { get; set; } = new();

    protected override void CopyTo(IntegrationRecord target)
    {
        base.CopyTo(target);

        // The attributes are shared, not copied: they are only ever replaced as a whole.
        var segment = (RoadSegmentColumns)target;
        segment.StatusId = StatusId;
        segment.StatusLabel = StatusLabel;
        segment.StartNodeId = StartNodeId;
        segment.EndNodeId = EndNodeId;
        segment.Attributes = Attributes;
    }
}

public class RoadSegmentRecord : RoadSegmentColumns, IVersionedRecord
{
    public IVersionRecord ToVersion(long position)
    {
        return CopyInto(new RoadSegmentVersionRecord { Position = position, Id = Id });
    }
}

public class RoadSegmentVersionRecord : RoadSegmentColumns, IVersionRecord
{
    public long Position { get; set; }
}

public class RoadSegmentRecordConfiguration : IEntityTypeConfiguration<RoadSegmentRecord>
{
    public void Configure(EntityTypeBuilder<RoadSegmentRecord> b)
    {
        b.ConfigureRoadSegment("road_segment_latest_items");
        b.HasKey(x => x.Id);
    }
}

public class RoadSegmentVersionRecordConfiguration : IEntityTypeConfiguration<RoadSegmentVersionRecord>
{
    public void Configure(EntityTypeBuilder<RoadSegmentVersionRecord> b)
    {
        b.ConfigureRoadSegment("road_segment_versions");
        b.HasKey(x => new { x.Position, x.Id });
        b.ConfigurePosition();

        b.HasIndex(x => x.Id);
    }
}

internal static class RoadSegmentColumnsConfiguration
{
    public static void ConfigureRoadSegment<T>(this EntityTypeBuilder<T> b, string tableName)
        where T : RoadSegmentColumns
    {
        b.ConfigureIntegrationRecord(tableName);

        b.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        b.Property(x => x.StatusId).HasColumnName("status_id");
        b.Property(x => x.StatusLabel).HasColumnName("status_label");
        b.Property(x => x.StartNodeId).HasColumnName("start_node_id");
        b.Property(x => x.EndNodeId).HasColumnName("end_node_id");
        b.Property(x => x.Attributes)
            .HasColumnName("attributes")
            .HasColumnType("jsonb")
            .HasConversion(x => x.ToJson(), x => RoadSegmentAttributesRecord.FromJson(x));
        b.ConfigureGeometry();

        b.HasIndex(x => x.StatusId);
        b.HasIndex(x => x.StartNodeId);
        b.HasIndex(x => x.EndNodeId);
    }
}
