namespace RoadRegistry.IntegrationV2.Schema.Records;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

// What the current state and a version of a road node have in common.
public abstract class RoadNodeColumns : BoundedIntegrationRecord
{
    public required int Id { get; set; }

    // Null until the RoadNodeTypeWasChanged that follows the inwinning of the road node.
    public int? TypeId { get; set; }
    public string? TypeLabel { get; set; }
    public bool Grensknoop { get; set; }

    protected override void CopyTo(IntegrationRecord target)
    {
        base.CopyTo(target);

        var node = (RoadNodeColumns)target;
        node.TypeId = TypeId;
        node.TypeLabel = TypeLabel;
        node.Grensknoop = Grensknoop;
    }
}

public class RoadNodeRecord : RoadNodeColumns, IVersionedRecord
{
    public IVersionRecord ToVersion(long position)
    {
        return CopyInto(new RoadNodeVersionRecord { Position = position, Id = Id });
    }
}

public class RoadNodeVersionRecord : RoadNodeColumns, IVersionRecord
{
    public long Position { get; set; }
}

public class RoadNodeRecordConfiguration : IEntityTypeConfiguration<RoadNodeRecord>
{
    public void Configure(EntityTypeBuilder<RoadNodeRecord> b)
    {
        b.ConfigureRoadNode("road_node_latest_items");
        b.HasKey(x => x.Id);
    }
}

public class RoadNodeVersionRecordConfiguration : IEntityTypeConfiguration<RoadNodeVersionRecord>
{
    public void Configure(EntityTypeBuilder<RoadNodeVersionRecord> b)
    {
        b.ConfigureRoadNode("road_node_versions");
        b.HasKey(x => new { x.Position, x.Id });
        b.ConfigurePosition();

        b.HasIndex(x => x.Id);
    }
}

internal static class RoadNodeColumnsConfiguration
{
    public static void ConfigureRoadNode<T>(this EntityTypeBuilder<T> b, string tableName)
        where T : RoadNodeColumns
    {
        b.ConfigureIntegrationRecord(tableName);

        b.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        b.Property(x => x.TypeId).HasColumnName("type_id");
        b.Property(x => x.TypeLabel).HasColumnName("type_label");
        b.Property(x => x.Grensknoop).HasColumnName("grensknoop");
        b.ConfigureGeometry();

        b.HasIndex(x => x.TypeId);
    }
}
