namespace RoadRegistry.IntegrationV1.Schema.Records;

using BackOffice;
using IntegrationV2.Schema.Records;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

// Something a road segment has, or had: what is taken off the road segment keeps its row, flagged is_removed. The id is
// the attribute id of the event.
public abstract class RoadSegmentAttributeRecord : IntegrationRecord
{
    public int Id { get; set; }
    public int RoadSegmentId { get; set; }
}

// A value that holds for a stretch of the road segment.
public abstract class RoadSegmentDynamicAttributeRecord : RoadSegmentAttributeRecord
{
    public int AsOfGeometryVersion { get; set; }
    public double FromPosition { get; set; }
    public double ToPosition { get; set; }
}

public class RoadSegmentLaneRecord : RoadSegmentDynamicAttributeRecord
{
    public int Count { get; set; }
    public int DirectionId { get; set; }
    public string DirectionLabel { get; set; } = null!;
}

public class RoadSegmentSurfaceRecord : RoadSegmentDynamicAttributeRecord
{
    public int TypeId { get; set; }
    public string TypeLabel { get; set; } = null!;
}

public class RoadSegmentWidthRecord : RoadSegmentDynamicAttributeRecord
{
    public int Width { get; set; }
    public string WidthLabel { get; set; } = null!;
}

public abstract class RoadSegmentRoadNumberRecord : RoadSegmentAttributeRecord
{
    public string Number { get; set; } = null!;
}

public class RoadSegmentEuropeanRoadRecord : RoadSegmentRoadNumberRecord
{
}

public class RoadSegmentNationalRoadRecord : RoadSegmentRoadNumberRecord
{
}

public class RoadSegmentNumberedRoadRecord : RoadSegmentRoadNumberRecord
{
    public int DirectionId { get; set; }
    public string DirectionLabel { get; set; } = null!;
    public int SequenceNumber { get; set; }
}

public class RoadSegmentLaneRecordConfiguration : IEntityTypeConfiguration<RoadSegmentLaneRecord>
{
    public void Configure(EntityTypeBuilder<RoadSegmentLaneRecord> b)
    {
        b.ConfigureDynamicAttribute("road_segment_lane_attribute_latest_items");
        b.Property(x => x.Count).HasColumnName("count");
        b.Property(x => x.DirectionId).HasColumnName("direction_id");
        b.Property(x => x.DirectionLabel).HasColumnName("direction_label");
        b.HasIndex(x => x.DirectionId);
    }
}

public class RoadSegmentSurfaceRecordConfiguration : IEntityTypeConfiguration<RoadSegmentSurfaceRecord>
{
    public void Configure(EntityTypeBuilder<RoadSegmentSurfaceRecord> b)
    {
        b.ConfigureDynamicAttribute("road_segment_surface_attribute_latest_items");
        b.Property(x => x.TypeId).HasColumnName("type_id");
        b.Property(x => x.TypeLabel).HasColumnName("type_label");
        b.HasIndex(x => x.TypeId);
    }
}

public class RoadSegmentWidthRecordConfiguration : IEntityTypeConfiguration<RoadSegmentWidthRecord>
{
    public void Configure(EntityTypeBuilder<RoadSegmentWidthRecord> b)
    {
        b.ConfigureDynamicAttribute("road_segment_width_attribute_latest_items");
        b.Property(x => x.Width).HasColumnName("width");
        b.Property(x => x.WidthLabel).HasColumnName("width_label");
        b.HasIndex(x => x.Width);
    }
}

public class RoadSegmentEuropeanRoadRecordConfiguration : IEntityTypeConfiguration<RoadSegmentEuropeanRoadRecord>
{
    public void Configure(EntityTypeBuilder<RoadSegmentEuropeanRoadRecord> b)
    {
        b.ConfigureRoadNumber("road_segment_european_road_attribute_latest_items");
    }
}

public class RoadSegmentNationalRoadRecordConfiguration : IEntityTypeConfiguration<RoadSegmentNationalRoadRecord>
{
    public void Configure(EntityTypeBuilder<RoadSegmentNationalRoadRecord> b)
    {
        b.ConfigureRoadNumber("road_segment_national_road_attribute_latest_items");
    }
}

public class RoadSegmentNumberedRoadRecordConfiguration : IEntityTypeConfiguration<RoadSegmentNumberedRoadRecord>
{
    public void Configure(EntityTypeBuilder<RoadSegmentNumberedRoadRecord> b)
    {
        b.ConfigureRoadNumber("road_segment_numbered_road_attribute_latest_items");
        b.Property(x => x.DirectionId).HasColumnName("direction_id");
        b.Property(x => x.DirectionLabel).HasColumnName("direction_label");
        b.Property(x => x.SequenceNumber).HasColumnName("sequence_number");
        b.HasIndex(x => x.DirectionId);
    }
}

internal static class RoadSegmentAttributeRecordConfiguration
{
    public static void ConfigureDynamicAttribute<T>(this EntityTypeBuilder<T> b, string tableName)
        where T : RoadSegmentDynamicAttributeRecord
    {
        b.ConfigureAttribute(tableName);
        b.Property(x => x.AsOfGeometryVersion).HasColumnName("as_of_geometry_version");
        b.Property(x => x.FromPosition).HasColumnName("from_position");
        b.Property(x => x.ToPosition).HasColumnName("to_position");
    }

    public static void ConfigureRoadNumber<T>(this EntityTypeBuilder<T> b, string tableName)
        where T : RoadSegmentRoadNumberRecord
    {
        b.ConfigureAttribute(tableName);
        b.Property(x => x.Number).HasColumnName("number");
        b.HasIndex(x => x.Number);
    }

    private static void ConfigureAttribute<T>(this EntityTypeBuilder<T> b, string tableName)
        where T : RoadSegmentAttributeRecord
    {
        b.ConfigureIntegrationRecord(tableName, WellKnownSchemas.IntegrationV1Schema);
        b.HasKey(x => x.Id);

        b.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        b.Property(x => x.RoadSegmentId).HasColumnName("road_segment_id");
    }
}
