namespace RoadRegistry.IntegrationV2.Schema.Records;

using System;
using BackOffice;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

// When an object was created in V1. Kept for the moment it is ingewonnen: the event of that does not carry it, and
// created_on has to say since when the object exists.
public class V1CreatedOnRecord
{
    public const string RoadNode = "road_node";
    public const string RoadSegment = "road_segment";
    public const string GradeSeparatedJunction = "grade_separated_junction";

    public required string ObjectType { get; init; }
    public required int Id { get; init; }
    public DateTimeOffset CreatedOnTimestamp { get; set; }
}

public class V1CreatedOnRecordConfiguration : IEntityTypeConfiguration<V1CreatedOnRecord>
{
    public void Configure(EntityTypeBuilder<V1CreatedOnRecord> b)
    {
        b.ToTable("v1_created_on", WellKnownSchemas.IntegrationV2Schema);
        b.HasKey(x => new { x.ObjectType, x.Id });

        b.Property(x => x.ObjectType).HasColumnName("object_type");
        b.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        b.Property(x => x.CreatedOnTimestamp).HasColumnName("created_on_timestamp");
    }
}
