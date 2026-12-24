namespace RoadRegistry.IntegrationV1.Schema.Records;

using BackOffice;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

// Something a road segment has, or had: what is taken off the road segment keeps its row, flagged is_removed. The id is
// the attribute id of the event. The classes without Record in their name are what the current state and a version have
// in common.
public abstract class RoadSegmentAttributeRecord : IntegrationRecord
{
    public int Id { get; set; }
    public int RoadSegmentId { get; set; }

    // Not a column. Set while the event that takes this off the road segment is applied, so the version of that event
    // can show it one last time, as removed. The versions after it leave it out.
    public bool IsRemovedByCurrentEvent { get; set; }

    protected override void CopyTo(IntegrationRecord target)
    {
        base.CopyTo(target);

        var attribute = (RoadSegmentAttributeRecord)target;
        attribute.Id = Id;
        attribute.RoadSegmentId = RoadSegmentId;
    }
}

// A value that holds for a stretch of the road segment.
public abstract class RoadSegmentDynamicAttributeRecord : RoadSegmentAttributeRecord
{
    public int AsOfGeometryVersion { get; set; }
    public double FromPosition { get; set; }
    public double ToPosition { get; set; }

    protected override void CopyTo(IntegrationRecord target)
    {
        base.CopyTo(target);

        var attribute = (RoadSegmentDynamicAttributeRecord)target;
        attribute.AsOfGeometryVersion = AsOfGeometryVersion;
        attribute.FromPosition = FromPosition;
        attribute.ToPosition = ToPosition;
    }
}

public abstract class RoadSegmentLaneColumns : RoadSegmentDynamicAttributeRecord
{
    public int Count { get; set; }
    public int DirectionId { get; set; }
    public string DirectionLabel { get; set; } = null!;

    protected override void CopyTo(IntegrationRecord target)
    {
        base.CopyTo(target);

        var lane = (RoadSegmentLaneColumns)target;
        lane.Count = Count;
        lane.DirectionId = DirectionId;
        lane.DirectionLabel = DirectionLabel;
    }
}

public abstract class RoadSegmentSurfaceColumns : RoadSegmentDynamicAttributeRecord
{
    public int TypeId { get; set; }
    public string TypeLabel { get; set; } = null!;

    protected override void CopyTo(IntegrationRecord target)
    {
        base.CopyTo(target);

        var surface = (RoadSegmentSurfaceColumns)target;
        surface.TypeId = TypeId;
        surface.TypeLabel = TypeLabel;
    }
}

public abstract class RoadSegmentWidthColumns : RoadSegmentDynamicAttributeRecord
{
    public int Width { get; set; }
    public string WidthLabel { get; set; } = null!;

    protected override void CopyTo(IntegrationRecord target)
    {
        base.CopyTo(target);

        var width = (RoadSegmentWidthColumns)target;
        width.Width = Width;
        width.WidthLabel = WidthLabel;
    }
}

public abstract class RoadSegmentRoadNumberRecord : RoadSegmentAttributeRecord
{
    public string Number { get; set; } = null!;

    protected override void CopyTo(IntegrationRecord target)
    {
        base.CopyTo(target);

        ((RoadSegmentRoadNumberRecord)target).Number = Number;
    }
}

public abstract class RoadSegmentNumberedRoadColumns : RoadSegmentRoadNumberRecord
{
    public int DirectionId { get; set; }
    public string DirectionLabel { get; set; } = null!;
    public int SequenceNumber { get; set; }

    protected override void CopyTo(IntegrationRecord target)
    {
        base.CopyTo(target);

        var road = (RoadSegmentNumberedRoadColumns)target;
        road.DirectionId = DirectionId;
        road.DirectionLabel = DirectionLabel;
        road.SequenceNumber = SequenceNumber;
    }
}

public class RoadSegmentLaneRecord : RoadSegmentLaneColumns
{
}

public class RoadSegmentSurfaceRecord : RoadSegmentSurfaceColumns
{
}

public class RoadSegmentWidthRecord : RoadSegmentWidthColumns
{
}

public class RoadSegmentEuropeanRoadRecord : RoadSegmentRoadNumberRecord
{
}

public class RoadSegmentNationalRoadRecord : RoadSegmentRoadNumberRecord
{
}

public class RoadSegmentNumberedRoadRecord : RoadSegmentNumberedRoadColumns
{
}

public class RoadSegmentLaneRecordConfiguration : IEntityTypeConfiguration<RoadSegmentLaneRecord>
{
    public void Configure(EntityTypeBuilder<RoadSegmentLaneRecord> b)
    {
        b.ConfigureLane("road_segment_lane_attribute_latest_items");
        b.HasKey(x => x.Id);
    }
}

public class RoadSegmentSurfaceRecordConfiguration : IEntityTypeConfiguration<RoadSegmentSurfaceRecord>
{
    public void Configure(EntityTypeBuilder<RoadSegmentSurfaceRecord> b)
    {
        b.ConfigureSurface("road_segment_surface_attribute_latest_items");
        b.HasKey(x => x.Id);
    }
}

public class RoadSegmentWidthRecordConfiguration : IEntityTypeConfiguration<RoadSegmentWidthRecord>
{
    public void Configure(EntityTypeBuilder<RoadSegmentWidthRecord> b)
    {
        b.ConfigureWidth("road_segment_width_attribute_latest_items");
        b.HasKey(x => x.Id);
    }
}

public class RoadSegmentEuropeanRoadRecordConfiguration : IEntityTypeConfiguration<RoadSegmentEuropeanRoadRecord>
{
    public void Configure(EntityTypeBuilder<RoadSegmentEuropeanRoadRecord> b)
    {
        b.ConfigureRoadNumber("road_segment_european_road_attribute_latest_items");
        b.HasKey(x => x.Id);
    }
}

public class RoadSegmentNationalRoadRecordConfiguration : IEntityTypeConfiguration<RoadSegmentNationalRoadRecord>
{
    public void Configure(EntityTypeBuilder<RoadSegmentNationalRoadRecord> b)
    {
        b.ConfigureRoadNumber("road_segment_national_road_attribute_latest_items");
        b.HasKey(x => x.Id);
    }
}

public class RoadSegmentNumberedRoadRecordConfiguration : IEntityTypeConfiguration<RoadSegmentNumberedRoadRecord>
{
    public void Configure(EntityTypeBuilder<RoadSegmentNumberedRoadRecord> b)
    {
        b.ConfigureNumberedRoad("road_segment_numbered_road_attribute_latest_items");
        b.HasKey(x => x.Id);
    }
}

// The columns, without the key: that of a version has the position in it.
internal static class RoadSegmentAttributeRecordConfiguration
{
    public static void ConfigureLane<T>(this EntityTypeBuilder<T> b, string tableName)
        where T : RoadSegmentLaneColumns
    {
        b.ConfigureDynamicAttribute(tableName);
        b.Property(x => x.Count).HasColumnName("count");
        b.Property(x => x.DirectionId).HasColumnName("direction_id");
        b.Property(x => x.DirectionLabel).HasColumnName("direction_label");
        b.HasIndex(x => x.DirectionId);
    }

    public static void ConfigureSurface<T>(this EntityTypeBuilder<T> b, string tableName)
        where T : RoadSegmentSurfaceColumns
    {
        b.ConfigureDynamicAttribute(tableName);
        b.Property(x => x.TypeId).HasColumnName("type_id");
        b.Property(x => x.TypeLabel).HasColumnName("type_label");
        b.HasIndex(x => x.TypeId);
    }

    public static void ConfigureWidth<T>(this EntityTypeBuilder<T> b, string tableName)
        where T : RoadSegmentWidthColumns
    {
        b.ConfigureDynamicAttribute(tableName);
        b.Property(x => x.Width).HasColumnName("width");
        b.Property(x => x.WidthLabel).HasColumnName("width_label");
        b.HasIndex(x => x.Width);
    }

    public static void ConfigureNumberedRoad<T>(this EntityTypeBuilder<T> b, string tableName)
        where T : RoadSegmentNumberedRoadColumns
    {
        b.ConfigureRoadNumber(tableName);
        b.Property(x => x.DirectionId).HasColumnName("direction_id");
        b.Property(x => x.DirectionLabel).HasColumnName("direction_label");
        b.Property(x => x.SequenceNumber).HasColumnName("sequence_number");
        b.HasIndex(x => x.DirectionId);
    }

    public static void ConfigureRoadNumber<T>(this EntityTypeBuilder<T> b, string tableName)
        where T : RoadSegmentRoadNumberRecord
    {
        b.ConfigureAttribute(tableName);
        b.Property(x => x.Number).HasColumnName("number");
        b.HasIndex(x => x.Number);
    }

    private static void ConfigureDynamicAttribute<T>(this EntityTypeBuilder<T> b, string tableName)
        where T : RoadSegmentDynamicAttributeRecord
    {
        b.ConfigureAttribute(tableName);
        b.Property(x => x.AsOfGeometryVersion).HasColumnName("as_of_geometry_version");
        b.Property(x => x.FromPosition).HasColumnName("from_position");
        b.Property(x => x.ToPosition).HasColumnName("to_position");
    }

    private static void ConfigureAttribute<T>(this EntityTypeBuilder<T> b, string tableName)
        where T : RoadSegmentAttributeRecord
    {
        b.ConfigureIntegrationRecord(tableName);

        b.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        b.Property(x => x.RoadSegmentId).HasColumnName("road_segment_id");
        b.Ignore(x => x.IsRemovedByCurrentEvent);
    }
}
