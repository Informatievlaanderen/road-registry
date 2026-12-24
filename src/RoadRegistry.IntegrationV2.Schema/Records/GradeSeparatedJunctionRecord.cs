namespace RoadRegistry.IntegrationV2.Schema.Records;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using NetTopologySuite.Geometries;

// Ongelijkgrondse kruising: what the current state and a version of one have in common.
public abstract class GradeSeparatedJunctionColumns : IntegrationRecord
{
    public required int Id { get; set; }

    public int LowerRoadSegmentId { get; set; }
    public int UpperRoadSegmentId { get; set; }
    public int TypeId { get; set; }
    public string TypeLabel { get; set; } = null!;

    // Null until the GradeSeparatedJunctionGeometryWasChanged that follows the inwinning of the junction.
    public Geometry? Geometry { get; set; }

    protected override void CopyTo(IntegrationRecord target)
    {
        base.CopyTo(target);

        var junction = (GradeSeparatedJunctionColumns)target;
        junction.LowerRoadSegmentId = LowerRoadSegmentId;
        junction.UpperRoadSegmentId = UpperRoadSegmentId;
        junction.TypeId = TypeId;
        junction.TypeLabel = TypeLabel;
        junction.Geometry = Geometry;
    }
}

public class GradeSeparatedJunctionRecord : GradeSeparatedJunctionColumns, IVersionedRecord
{
    public IVersionRecord ToVersion(long position)
    {
        return CopyInto(new GradeSeparatedJunctionVersionRecord { Position = position, Id = Id });
    }
}

public class GradeSeparatedJunctionVersionRecord : GradeSeparatedJunctionColumns, IVersionRecord
{
    public long Position { get; set; }
}

public class GradeSeparatedJunctionRecordConfiguration : IEntityTypeConfiguration<GradeSeparatedJunctionRecord>
{
    public void Configure(EntityTypeBuilder<GradeSeparatedJunctionRecord> b)
    {
        b.ConfigureGradeSeparatedJunction("grade_separated_junction_latest_items");
        b.HasKey(x => x.Id);
    }
}

public class GradeSeparatedJunctionVersionRecordConfiguration : IEntityTypeConfiguration<GradeSeparatedJunctionVersionRecord>
{
    public void Configure(EntityTypeBuilder<GradeSeparatedJunctionVersionRecord> b)
    {
        b.ConfigureGradeSeparatedJunction("grade_separated_junction_versions");
        b.HasKey(x => new { x.Position, x.Id });
        b.ConfigurePosition();

        b.HasIndex(x => x.Id);
    }
}

internal static class GradeSeparatedJunctionColumnsConfiguration
{
    public static void ConfigureGradeSeparatedJunction<T>(this EntityTypeBuilder<T> b, string tableName)
        where T : GradeSeparatedJunctionColumns
    {
        b.ConfigureIntegrationRecord(tableName);

        b.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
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
