namespace RoadRegistry.IntegrationV2.Schema.Records;

using System;
using BackOffice;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

// Onterechte validatieknoop: a validatieknoop between two road segments that could be one road. A row means the road
// node is unjustified as things are now; the row goes when it no longer is. Derived from the road nodes and road
// segments around it, not from an event of its own, so it has no history and no is_removed.
public class UnjustifiedValidationRoadNodeRecord
{
    public required int RoadNodeId { get; init; }

    // The two road segments the road node lies between, the lowest id first.
    public int RoadSegmentId1 { get; set; }
    public int RoadSegmentId2 { get; set; }

    // The moment of the last event in the batch that made it unjustified.
    public DateTimeOffset DetectedOnTimestamp { get; set; }
}

// Onterechte gelijkgrondse kruising: a gelijkgrondse kruising of two road segments that share a type of traffic where
// they cross, so that traffic can go from the one to the other. A row means the junction is unjustified as things are now.
public class UnjustifiedGradeJunctionRecord
{
    public required int GradeJunctionId { get; init; }

    public int RoadSegmentId1 { get; set; }
    public int RoadSegmentId2 { get; set; }

    public DateTimeOffset DetectedOnTimestamp { get; set; }
}

public class UnjustifiedValidationRoadNodeRecordConfiguration : IEntityTypeConfiguration<UnjustifiedValidationRoadNodeRecord>
{
    public void Configure(EntityTypeBuilder<UnjustifiedValidationRoadNodeRecord> b)
    {
        b.ToTable("unjustified_validation_road_nodes", WellKnownSchemas.IntegrationV2Schema);
        b.HasKey(x => x.RoadNodeId);

        b.Property(x => x.RoadNodeId).HasColumnName("road_node_id").ValueGeneratedNever();
        b.Property(x => x.RoadSegmentId1).HasColumnName("road_segment_id_1");
        b.Property(x => x.RoadSegmentId2).HasColumnName("road_segment_id_2");
        b.Property(x => x.DetectedOnTimestamp).HasColumnName("detected_on_timestamp");

        b.HasIndex(x => x.RoadSegmentId1);
        b.HasIndex(x => x.RoadSegmentId2);
    }
}

public class UnjustifiedGradeJunctionRecordConfiguration : IEntityTypeConfiguration<UnjustifiedGradeJunctionRecord>
{
    public void Configure(EntityTypeBuilder<UnjustifiedGradeJunctionRecord> b)
    {
        b.ToTable("unjustified_grade_junctions", WellKnownSchemas.IntegrationV2Schema);
        b.HasKey(x => x.GradeJunctionId);

        b.Property(x => x.GradeJunctionId).HasColumnName("grade_junction_id").ValueGeneratedNever();
        b.Property(x => x.RoadSegmentId1).HasColumnName("road_segment_id_1");
        b.Property(x => x.RoadSegmentId2).HasColumnName("road_segment_id_2");
        b.Property(x => x.DetectedOnTimestamp).HasColumnName("detected_on_timestamp");

        b.HasIndex(x => x.RoadSegmentId1);
        b.HasIndex(x => x.RoadSegmentId2);
    }
}
