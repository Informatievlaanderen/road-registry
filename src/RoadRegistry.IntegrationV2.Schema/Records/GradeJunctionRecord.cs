namespace RoadRegistry.IntegrationV2.Schema.Records;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using NetTopologySuite.Geometries;

// Gelijkgrondse kruising. Only exists for road segments that are ingewonnen, so it needs no IsV2.
public class GradeJunctionRecord : IntegrationRecord
{
    public required int Id { get; set; }
    public int RoadSegmentId1 { get; set; }
    public int RoadSegmentId2 { get; set; }
    public Geometry Geometry { get; set; } = null!;
}

public class GradeJunctionRecordConfiguration : IEntityTypeConfiguration<GradeJunctionRecord>
{
    public void Configure(EntityTypeBuilder<GradeJunctionRecord> b)
    {
        b.ConfigureIntegrationRecord("grade_junction_latest_items_v2");
        b.HasKey(x => x.Id);

        b.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        b.Property(x => x.RoadSegmentId1).HasColumnName("road_segment_id_1");
        b.Property(x => x.RoadSegmentId2).HasColumnName("road_segment_id_2");
        b.Property(x => x.Geometry).HasColumnName("geometry").HasColumnType(IntegrationRecordConfiguration.GeometryColumnType);

        b.HasIndex(x => x.RoadSegmentId1);
        b.HasIndex(x => x.RoadSegmentId2);
        b.HasIndex(x => x.Geometry).HasMethod("GIST");
    }
}
