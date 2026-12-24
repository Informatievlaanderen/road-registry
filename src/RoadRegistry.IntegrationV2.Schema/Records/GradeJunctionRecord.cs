namespace RoadRegistry.IntegrationV2.Schema.Records;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using NetTopologySuite.Geometries;

// Gelijkgrondse kruising. V1 does not have them. What the current state and a version of one have in common.
public abstract class GradeJunctionColumns : IntegrationRecord
{
    public required int Id { get; set; }
    public int RoadSegmentId1 { get; set; }
    public int RoadSegmentId2 { get; set; }
    public Geometry Geometry { get; set; } = null!;

    protected override void CopyTo(IntegrationRecord target)
    {
        base.CopyTo(target);

        var junction = (GradeJunctionColumns)target;
        junction.RoadSegmentId1 = RoadSegmentId1;
        junction.RoadSegmentId2 = RoadSegmentId2;
        junction.Geometry = Geometry;
    }
}

public class GradeJunctionRecord : GradeJunctionColumns, IVersionedRecord
{
    public IVersionRecord ToVersion(long position)
    {
        return CopyInto(new GradeJunctionVersionRecord { Position = position, Id = Id });
    }
}

public class GradeJunctionVersionRecord : GradeJunctionColumns, IVersionRecord
{
    public long Position { get; set; }
}

public class GradeJunctionRecordConfiguration : IEntityTypeConfiguration<GradeJunctionRecord>
{
    public void Configure(EntityTypeBuilder<GradeJunctionRecord> b)
    {
        b.ConfigureGradeJunction("grade_junction_latest_items");
        b.HasKey(x => x.Id);
    }
}

public class GradeJunctionVersionRecordConfiguration : IEntityTypeConfiguration<GradeJunctionVersionRecord>
{
    public void Configure(EntityTypeBuilder<GradeJunctionVersionRecord> b)
    {
        b.ConfigureGradeJunction("grade_junction_versions");
        b.HasKey(x => new { x.Position, x.Id });
        b.ConfigurePosition();

        b.HasIndex(x => x.Id);
    }
}

internal static class GradeJunctionColumnsConfiguration
{
    public static void ConfigureGradeJunction<T>(this EntityTypeBuilder<T> b, string tableName)
        where T : GradeJunctionColumns
    {
        b.ConfigureIntegrationRecord(tableName);

        b.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        b.Property(x => x.RoadSegmentId1).HasColumnName("road_segment_id_1");
        b.Property(x => x.RoadSegmentId2).HasColumnName("road_segment_id_2");
        b.Property(x => x.Geometry).HasColumnName("geometry").HasColumnType(IntegrationRecordConfiguration.GeometryColumnType);

        b.HasIndex(x => x.RoadSegmentId1);
        b.HasIndex(x => x.RoadSegmentId2);
        b.HasIndex(x => x.Geometry).HasMethod("GIST");
    }
}
