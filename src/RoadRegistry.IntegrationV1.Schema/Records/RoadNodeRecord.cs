namespace RoadRegistry.IntegrationV1.Schema.Records;

using BackOffice;
using IntegrationV2.Schema.Records;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

public class RoadNodeRecord : BoundedIntegrationRecord
{
    public required int Id { get; set; }
    public int Version { get; set; }
    public int TypeId { get; set; }
    public string TypeLabel { get; set; } = null!;
}

public class RoadNodeRecordConfiguration : IEntityTypeConfiguration<RoadNodeRecord>
{
    public void Configure(EntityTypeBuilder<RoadNodeRecord> b)
    {
        b.ConfigureIntegrationRecord("road_node_latest_items", WellKnownSchemas.IntegrationV1Schema);
        b.HasKey(x => x.Id);

        b.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        b.Property(x => x.Version).HasColumnName("version");
        b.Property(x => x.TypeId).HasColumnName("type_id");
        b.Property(x => x.TypeLabel).HasColumnName("type_label");
        b.ConfigureGeometry(IntegrationRecordConfiguration.GeometryColumnTypeV1);

        b.HasIndex(x => x.TypeId);
    }
}
