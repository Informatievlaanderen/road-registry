namespace RoadRegistry.IntegrationV2.Schema.Records;

using BackOffice;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

// A value that holds for a stretch of the road segment. These rows have no is_removed: they are kept when their road
// segment is removed, so a query that has to leave out removed road segments joins road_segment_latest_items.
public abstract class RoadSegmentAttributeRecord
{
    public long Id { get; set; }
    public int RoadSegmentId { get; set; }
    public double FromPosition { get; set; }
    public double ToPosition { get; set; }
}

public class RoadSegmentMorphologyRecord : RoadSegmentAttributeRecord
{
    public int MorphologyId { get; set; }
    public string MorphologyLabel { get; set; } = null!;
}

public class RoadSegmentCategoryRecord : RoadSegmentAttributeRecord
{
    public string CategoryId { get; set; } = null!;
    public string CategoryLabel { get; set; } = null!;
}

public class RoadSegmentAccessRestrictionRecord : RoadSegmentAttributeRecord
{
    public int AccessRestrictionId { get; set; }
    public string AccessRestrictionLabel { get; set; } = null!;
}

public class RoadSegmentSurfaceRecord : RoadSegmentAttributeRecord
{
    public int SurfaceTypeId { get; set; }
    public string SurfaceTypeLabel { get; set; } = null!;
}

// -8 (niet gekend) and -9 (niet van toepassing) are stored as such.
public class RoadSegmentStreetNameRecord : RoadSegmentAttributeRecord
{
    public int SideId { get; set; }
    public string SideLabel { get; set; } = null!;
    public int StreetNameId { get; set; }
}

public class RoadSegmentMaintainerRecord : RoadSegmentAttributeRecord
{
    public int SideId { get; set; }
    public string SideLabel { get; set; } = null!;
    public string MaintainerId { get; set; } = null!;
}

public class RoadSegmentTrafficDirectionRecord : RoadSegmentAttributeRecord
{
    public const string Car = "car";
    public const string Bike = "bike";
    public const string Pedestrian = "pedestrian";

    public string TrafficType { get; set; } = null!;
    public int DirectionId { get; set; }
    public string DirectionLabel { get; set; } = null!;
}

public class RoadSegmentMorphologyRecordConfiguration : IEntityTypeConfiguration<RoadSegmentMorphologyRecord>
{
    public void Configure(EntityTypeBuilder<RoadSegmentMorphologyRecord> b)
    {
        b.ConfigureRoadSegmentAttribute("road_segment_morphology_attribute_latest_items");
        b.Property(x => x.MorphologyId).HasColumnName("morphology_id");
        b.Property(x => x.MorphologyLabel).HasColumnName("morphology_label");
        b.HasIndex(x => x.MorphologyId);
    }
}

public class RoadSegmentCategoryRecordConfiguration : IEntityTypeConfiguration<RoadSegmentCategoryRecord>
{
    public void Configure(EntityTypeBuilder<RoadSegmentCategoryRecord> b)
    {
        b.ConfigureRoadSegmentAttribute("road_segment_category_attribute_latest_items");
        b.Property(x => x.CategoryId).HasColumnName("category_id");
        b.Property(x => x.CategoryLabel).HasColumnName("category_label");
        b.HasIndex(x => x.CategoryId);
    }
}

public class RoadSegmentAccessRestrictionRecordConfiguration : IEntityTypeConfiguration<RoadSegmentAccessRestrictionRecord>
{
    public void Configure(EntityTypeBuilder<RoadSegmentAccessRestrictionRecord> b)
    {
        b.ConfigureRoadSegmentAttribute("road_segment_access_restriction_attribute_latest_items");
        b.Property(x => x.AccessRestrictionId).HasColumnName("access_restriction_id");
        b.Property(x => x.AccessRestrictionLabel).HasColumnName("access_restriction_label");
        b.HasIndex(x => x.AccessRestrictionId);
    }
}

public class RoadSegmentSurfaceRecordConfiguration : IEntityTypeConfiguration<RoadSegmentSurfaceRecord>
{
    public void Configure(EntityTypeBuilder<RoadSegmentSurfaceRecord> b)
    {
        b.ConfigureRoadSegmentAttribute("road_segment_surface_attribute_latest_items");
        b.Property(x => x.SurfaceTypeId).HasColumnName("surface_type_id");
        b.Property(x => x.SurfaceTypeLabel).HasColumnName("surface_type_label");
        b.HasIndex(x => x.SurfaceTypeId);
    }
}

public class RoadSegmentStreetNameRecordConfiguration : IEntityTypeConfiguration<RoadSegmentStreetNameRecord>
{
    public void Configure(EntityTypeBuilder<RoadSegmentStreetNameRecord> b)
    {
        b.ConfigureRoadSegmentAttribute("road_segment_street_name_attribute_latest_items");
        b.Property(x => x.SideId).HasColumnName("side_id");
        b.Property(x => x.SideLabel).HasColumnName("side_label");
        b.Property(x => x.StreetNameId).HasColumnName("street_name_id");
        b.HasIndex(x => x.StreetNameId);
    }
}

public class RoadSegmentMaintainerRecordConfiguration : IEntityTypeConfiguration<RoadSegmentMaintainerRecord>
{
    public void Configure(EntityTypeBuilder<RoadSegmentMaintainerRecord> b)
    {
        b.ConfigureRoadSegmentAttribute("road_segment_maintainer_attribute_latest_items");
        b.Property(x => x.SideId).HasColumnName("side_id");
        b.Property(x => x.SideLabel).HasColumnName("side_label");
        b.Property(x => x.MaintainerId).HasColumnName("maintainer_id");
        b.HasIndex(x => x.MaintainerId);
    }
}

public class RoadSegmentTrafficDirectionRecordConfiguration : IEntityTypeConfiguration<RoadSegmentTrafficDirectionRecord>
{
    public void Configure(EntityTypeBuilder<RoadSegmentTrafficDirectionRecord> b)
    {
        b.ConfigureRoadSegmentAttribute("road_segment_traffic_direction_attribute_latest_items");
        b.Property(x => x.TrafficType).HasColumnName("traffic_type");
        b.Property(x => x.DirectionId).HasColumnName("direction_id");
        b.Property(x => x.DirectionLabel).HasColumnName("direction_label");
        b.HasIndex(x => new { x.TrafficType, x.DirectionId });
    }
}

internal static class RoadSegmentAttributeRecordConfiguration
{
    public static void ConfigureRoadSegmentAttribute<T>(this EntityTypeBuilder<T> b, string tableName)
        where T : RoadSegmentAttributeRecord
    {
        b.ToTable(tableName, WellKnownSchemas.IntegrationV2Schema);
        b.HasKey(x => x.Id);

        b.Property(x => x.Id).HasColumnName("id");
        b.Property(x => x.RoadSegmentId).HasColumnName("road_segment_id");
        b.Property(x => x.FromPosition).HasColumnName("from_position");
        b.Property(x => x.ToPosition).HasColumnName("to_position");
    }
}
