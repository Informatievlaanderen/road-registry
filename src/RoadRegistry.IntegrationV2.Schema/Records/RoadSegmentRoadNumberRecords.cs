namespace RoadRegistry.IntegrationV2.Schema.Records;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

// A road number a road segment is, or was, part of: taking the segment off the road flags the row is_removed.
public abstract class RoadSegmentRoadNumberRecord : IntegrationRecord
{
    public int RoadSegmentId { get; set; }
    public string Number { get; set; } = null!;
}

public class RoadSegmentEuropeanRoadRecord : RoadSegmentRoadNumberRecord;

public class RoadSegmentNationalRoadRecord : RoadSegmentRoadNumberRecord;

public class RoadSegmentEuropeanRoadRecordConfiguration : IEntityTypeConfiguration<RoadSegmentEuropeanRoadRecord>
{
    public void Configure(EntityTypeBuilder<RoadSegmentEuropeanRoadRecord> b)
    {
        b.ConfigureRoadNumber("road_segment_european_road_attribute_latest_items_v2");
    }
}

public class RoadSegmentNationalRoadRecordConfiguration : IEntityTypeConfiguration<RoadSegmentNationalRoadRecord>
{
    public void Configure(EntityTypeBuilder<RoadSegmentNationalRoadRecord> b)
    {
        b.ConfigureRoadNumber("road_segment_national_road_attribute_latest_items_v2");
    }
}

internal static class RoadSegmentRoadNumberRecordConfiguration
{
    public static void ConfigureRoadNumber<T>(this EntityTypeBuilder<T> b, string tableName)
        where T : RoadSegmentRoadNumberRecord
    {
        b.ConfigureIntegrationRecord(tableName);
        b.HasKey(x => new { x.RoadSegmentId, x.Number });

        b.Property(x => x.RoadSegmentId).HasColumnName("road_segment_id");
        b.Property(x => x.Number).HasColumnName("number");

        b.HasIndex(x => x.Number);
    }
}
