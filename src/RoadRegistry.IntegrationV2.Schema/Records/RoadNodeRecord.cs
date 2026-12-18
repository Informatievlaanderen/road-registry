namespace RoadRegistry.IntegrationV2.Schema.Records;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

public class RoadNodeRecord : BoundedIntegrationRecord
{
    public required int Id { get; set; }

    // Null until the RoadNodeTypeWasChanged that follows the inwinning of the road node.
    public int? TypeId { get; set; }
    public string? TypeLabel { get; set; }
    public bool Grensknoop { get; set; }
}

public class RoadNodeRecordConfiguration : IEntityTypeConfiguration<RoadNodeRecord>
{
    public void Configure(EntityTypeBuilder<RoadNodeRecord> b)
    {
        b.ConfigureIntegrationRecord("road_node_latest_items");
        b.HasKey(x => x.Id);

        b.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        b.Property(x => x.TypeId).HasColumnName("type_id");
        b.Property(x => x.TypeLabel).HasColumnName("type_label");
        b.Property(x => x.Grensknoop).HasColumnName("grensknoop");
        b.ConfigureGeometry();

        b.HasIndex(x => x.TypeId);
    }
}
