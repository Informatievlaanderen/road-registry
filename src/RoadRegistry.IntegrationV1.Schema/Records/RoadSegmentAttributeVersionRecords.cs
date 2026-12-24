namespace RoadRegistry.IntegrationV1.Schema.Records;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

// What a version of a road segment had on it. Belongs to the version of the road segment at the same position.
public class RoadSegmentLaneVersionRecord : RoadSegmentLaneColumns, IVersionRecord
{
    public long Position { get; set; }
}

public class RoadSegmentSurfaceVersionRecord : RoadSegmentSurfaceColumns, IVersionRecord
{
    public long Position { get; set; }
}

public class RoadSegmentWidthVersionRecord : RoadSegmentWidthColumns, IVersionRecord
{
    public long Position { get; set; }
}

public class RoadSegmentEuropeanRoadVersionRecord : RoadSegmentRoadNumberRecord, IVersionRecord
{
    public long Position { get; set; }
}

public class RoadSegmentNationalRoadVersionRecord : RoadSegmentRoadNumberRecord, IVersionRecord
{
    public long Position { get; set; }
}

public class RoadSegmentNumberedRoadVersionRecord : RoadSegmentNumberedRoadColumns, IVersionRecord
{
    public long Position { get; set; }
}

public class RoadSegmentLaneVersionRecordConfiguration : IEntityTypeConfiguration<RoadSegmentLaneVersionRecord>
{
    public void Configure(EntityTypeBuilder<RoadSegmentLaneVersionRecord> b)
    {
        b.ConfigureLane("road_segment_lane_attribute_versions");
        b.HasKey(x => new { x.Position, x.Id });
        b.ConfigureAttributeVersion();
    }
}

public class RoadSegmentSurfaceVersionRecordConfiguration : IEntityTypeConfiguration<RoadSegmentSurfaceVersionRecord>
{
    public void Configure(EntityTypeBuilder<RoadSegmentSurfaceVersionRecord> b)
    {
        b.ConfigureSurface("road_segment_surface_attribute_versions");
        b.HasKey(x => new { x.Position, x.Id });
        b.ConfigureAttributeVersion();
    }
}

public class RoadSegmentWidthVersionRecordConfiguration : IEntityTypeConfiguration<RoadSegmentWidthVersionRecord>
{
    public void Configure(EntityTypeBuilder<RoadSegmentWidthVersionRecord> b)
    {
        b.ConfigureWidth("road_segment_width_attribute_versions");
        b.HasKey(x => new { x.Position, x.Id });
        b.ConfigureAttributeVersion();
    }
}

public class RoadSegmentEuropeanRoadVersionRecordConfiguration : IEntityTypeConfiguration<RoadSegmentEuropeanRoadVersionRecord>
{
    public void Configure(EntityTypeBuilder<RoadSegmentEuropeanRoadVersionRecord> b)
    {
        b.ConfigureRoadNumber("road_segment_european_road_attribute_versions");
        b.HasKey(x => new { x.Position, x.Id });
        b.ConfigureAttributeVersion();
    }
}

public class RoadSegmentNationalRoadVersionRecordConfiguration : IEntityTypeConfiguration<RoadSegmentNationalRoadVersionRecord>
{
    public void Configure(EntityTypeBuilder<RoadSegmentNationalRoadVersionRecord> b)
    {
        b.ConfigureRoadNumber("road_segment_national_road_attribute_versions");
        b.HasKey(x => new { x.Position, x.Id });
        b.ConfigureAttributeVersion();
    }
}

public class RoadSegmentNumberedRoadVersionRecordConfiguration : IEntityTypeConfiguration<RoadSegmentNumberedRoadVersionRecord>
{
    public void Configure(EntityTypeBuilder<RoadSegmentNumberedRoadVersionRecord> b)
    {
        b.ConfigureNumberedRoad("road_segment_numbered_road_attribute_versions");
        b.HasKey(x => new { x.Position, x.Id });
        b.ConfigureAttributeVersion();
    }
}

internal static class RoadSegmentAttributeVersionRecordConfiguration
{
    public static void ConfigureAttributeVersion<T>(this EntityTypeBuilder<T> b)
        where T : RoadSegmentAttributeRecord, IVersionRecord
    {
        b.ConfigurePosition();
        b.HasIndex(x => x.Id);
    }
}
