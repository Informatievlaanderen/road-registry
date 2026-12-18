namespace RoadRegistry.IntegrationV1.Schema.Records;

using System;
using BackOffice;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

// An object that was deleted here because it is ingewonnen, or was removed by it. Tells a V1 change that comes too late from
// one to an object that was never here.
public class MigratedObjectRecord
{
    public required string ObjectType { get; init; }
    public required int Id { get; init; }

    public static string ObjectTypeOf<T>()
        where T : IntegrationRecord
    {
        return typeof(T) == typeof(RoadNodeRecord) ? "road_node"
            : typeof(T) == typeof(RoadSegmentRecord) ? "road_segment"
            : typeof(T) == typeof(GradeSeparatedJunctionRecord) ? "grade_separated_junction"
            : throw new NotSupportedException($"{typeof(T).Name} is not migrated on its own.");
    }
}

public class MigratedObjectRecordConfiguration : IEntityTypeConfiguration<MigratedObjectRecord>
{
    public void Configure(EntityTypeBuilder<MigratedObjectRecord> b)
    {
        b.ToTable("migrated_object", WellKnownSchemas.IntegrationV1Schema);
        b.HasKey(x => new { x.ObjectType, x.Id });

        b.Property(x => x.ObjectType).HasColumnName("object_type");
        b.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
    }
}
