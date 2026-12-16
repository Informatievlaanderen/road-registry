namespace RoadRegistry.IntegrationV1.Schema.Records;

using BackOffice;
using IntegrationV2.Schema.Records;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

// Ongelijkgrondse kruising.
public class GradeSeparatedJunctionRecord : IntegrationRecord
{
    public required int Id { get; set; }
    public int LowerRoadSegmentId { get; set; }
    public int UpperRoadSegmentId { get; set; }
    public int TypeId { get; set; }
    public string TypeLabel { get; set; } = null!;
}

public class GradeSeparatedJunctionRecordConfiguration : IEntityTypeConfiguration<GradeSeparatedJunctionRecord>
{
    public void Configure(EntityTypeBuilder<GradeSeparatedJunctionRecord> b)
    {
        b.ConfigureIntegrationRecord("grade_separated_junction_latest_items", WellKnownSchemas.IntegrationV1Schema);
        b.HasKey(x => x.Id);

        b.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        b.Property(x => x.LowerRoadSegmentId).HasColumnName("lower_road_segment_id");
        b.Property(x => x.UpperRoadSegmentId).HasColumnName("upper_road_segment_id");
        b.Property(x => x.TypeId).HasColumnName("type_id");
        b.Property(x => x.TypeLabel).HasColumnName("type_label");

        b.HasIndex(x => x.LowerRoadSegmentId);
        b.HasIndex(x => x.UpperRoadSegmentId);
        b.HasIndex(x => x.TypeId);
    }
}
