namespace RoadRegistry.IntegrationV2.Schema.Records;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using NetTopologySuite.Geometries;

// Ongelijkgrondse kruising.
public class GradeSeparatedJunctionRecord : IntegrationRecord
{
    public required int Id { get; set; }

    // Whether the junction is ingewonnen.
    public bool IsV2 { get; set; }

    public int LowerRoadSegmentId { get; set; }
    public int UpperRoadSegmentId { get; set; }
    public int? TypeId { get; set; }
    public string? TypeLabel { get; set; }

    // Not every V1 junction has one.
    public Geometry? Geometry { get; set; }
}

public class GradeSeparatedJunctionRecordConfiguration : IEntityTypeConfiguration<GradeSeparatedJunctionRecord>
{
    public void Configure(EntityTypeBuilder<GradeSeparatedJunctionRecord> b)
    {
        b.ConfigureIntegrationRecord("grade_separated_junction_latest_items_v2");
        b.HasKey(x => x.Id);

        b.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        b.Property(x => x.IsV2).HasColumnName("is_v2");
        b.Property(x => x.LowerRoadSegmentId).HasColumnName("lower_road_segment_id");
        b.Property(x => x.UpperRoadSegmentId).HasColumnName("upper_road_segment_id");
        b.Property(x => x.TypeId).HasColumnName("type_id");
        b.Property(x => x.TypeLabel).HasColumnName("type_label");
        b.Property(x => x.Geometry).HasColumnName("geometry").HasColumnType(IntegrationRecordConfiguration.GeometryColumnType);

        b.HasIndex(x => x.LowerRoadSegmentId);
        b.HasIndex(x => x.UpperRoadSegmentId);
        b.HasIndex(x => x.TypeId);
        b.HasIndex(x => x.Geometry).HasMethod("GIST");
    }
}
