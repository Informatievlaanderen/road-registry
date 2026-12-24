namespace RoadRegistry.IntegrationV1.Schema.Records;

using System.Collections.Generic;
using System.Linq;
using BackOffice;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

// What the current state and a version of a road segment have in common.
public abstract class RoadSegmentColumns : BoundedIntegrationRecord
{
    public required int Id { get; set; }
    public int Version { get; set; }
    public int GeometryVersion { get; set; }

    // 0 is "no road node" in V1.
    public int StartNodeId { get; set; }
    public int EndNodeId { get; set; }

    public int StatusId { get; set; }
    public string StatusLabel { get; set; } = null!;
    public int MethodId { get; set; }
    public string MethodLabel { get; set; } = null!;
    public int MorphologyId { get; set; }
    public string MorphologyLabel { get; set; } = null!;
    public string CategoryId { get; set; } = null!;
    public string CategoryLabel { get; set; } = null!;
    public int AccessRestrictionId { get; set; }
    public string AccessRestrictionLabel { get; set; } = null!;
    public string MaintainerId { get; set; } = null!;
    public int? LeftSideStreetNameId { get; set; }
    public int? RightSideStreetNameId { get; set; }

    protected override void CopyTo(IntegrationRecord target)
    {
        base.CopyTo(target);

        var segment = (RoadSegmentColumns)target;
        segment.Version = Version;
        segment.GeometryVersion = GeometryVersion;
        segment.StartNodeId = StartNodeId;
        segment.EndNodeId = EndNodeId;
        segment.StatusId = StatusId;
        segment.StatusLabel = StatusLabel;
        segment.MethodId = MethodId;
        segment.MethodLabel = MethodLabel;
        segment.MorphologyId = MorphologyId;
        segment.MorphologyLabel = MorphologyLabel;
        segment.CategoryId = CategoryId;
        segment.CategoryLabel = CategoryLabel;
        segment.AccessRestrictionId = AccessRestrictionId;
        segment.AccessRestrictionLabel = AccessRestrictionLabel;
        segment.MaintainerId = MaintainerId;
        segment.LeftSideStreetNameId = LeftSideStreetNameId;
        segment.RightSideStreetNameId = RightSideStreetNameId;
    }
}

// A road segment with everything that hangs under it, loaded and written as a whole.
public class RoadSegmentRecord : RoadSegmentColumns, IVersionedRecord
{
    public List<RoadSegmentLaneRecord> Lanes { get; } = [];
    public List<RoadSegmentSurfaceRecord> Surfaces { get; } = [];
    public List<RoadSegmentWidthRecord> Widths { get; } = [];
    public List<RoadSegmentEuropeanRoadRecord> EuropeanRoads { get; } = [];
    public List<RoadSegmentNationalRoadRecord> NationalRoads { get; } = [];
    public List<RoadSegmentNumberedRoadRecord> NumberedRoads { get; } = [];

    // With what is on the road segment, and what the current event took off it. What was taken off before is left out.
    public IMigratableVersionRecord ToVersion(long position)
    {
        var version = CopyInto(new RoadSegmentVersionRecord { Position = position, Id = Id });
        version.Lanes.AddRange(VersionsOf<RoadSegmentLaneRecord, RoadSegmentLaneVersionRecord>(Lanes, position));
        version.Surfaces.AddRange(VersionsOf<RoadSegmentSurfaceRecord, RoadSegmentSurfaceVersionRecord>(Surfaces, position));
        version.Widths.AddRange(VersionsOf<RoadSegmentWidthRecord, RoadSegmentWidthVersionRecord>(Widths, position));
        version.EuropeanRoads.AddRange(VersionsOf<RoadSegmentEuropeanRoadRecord, RoadSegmentEuropeanRoadVersionRecord>(EuropeanRoads, position));
        version.NationalRoads.AddRange(VersionsOf<RoadSegmentNationalRoadRecord, RoadSegmentNationalRoadVersionRecord>(NationalRoads, position));
        version.NumberedRoads.AddRange(VersionsOf<RoadSegmentNumberedRoadRecord, RoadSegmentNumberedRoadVersionRecord>(NumberedRoads, position));
        return version;
    }

    private static IEnumerable<TVersion> VersionsOf<TRecord, TVersion>(List<TRecord> records, long position)
        where TRecord : RoadSegmentAttributeRecord
        where TVersion : RoadSegmentAttributeRecord, IVersionRecord, new()
    {
        foreach (var record in records.Where(x => !x.IsRemoved || x.IsRemovedByCurrentEvent))
        {
            record.IsRemovedByCurrentEvent = false;
            yield return record.CopyInto(new TVersion { Position = position });
        }
    }
}

public class RoadSegmentVersionRecord : RoadSegmentColumns, IMigratableVersionRecord
{
    public long Position { get; set; }
    public bool IsMigrated { get; set; }

    public List<RoadSegmentLaneVersionRecord> Lanes { get; } = [];
    public List<RoadSegmentSurfaceVersionRecord> Surfaces { get; } = [];
    public List<RoadSegmentWidthVersionRecord> Widths { get; } = [];
    public List<RoadSegmentEuropeanRoadVersionRecord> EuropeanRoads { get; } = [];
    public List<RoadSegmentNationalRoadVersionRecord> NationalRoads { get; } = [];
    public List<RoadSegmentNumberedRoadVersionRecord> NumberedRoads { get; } = [];
}

public class RoadSegmentRecordConfiguration : IEntityTypeConfiguration<RoadSegmentRecord>
{
    public void Configure(EntityTypeBuilder<RoadSegmentRecord> b)
    {
        b.ConfigureRoadSegment("road_segment_latest_items");
        b.HasKey(x => x.Id);

        b.HasMany(x => x.Lanes).WithOne().HasForeignKey(x => x.RoadSegmentId);
        b.HasMany(x => x.Surfaces).WithOne().HasForeignKey(x => x.RoadSegmentId);
        b.HasMany(x => x.Widths).WithOne().HasForeignKey(x => x.RoadSegmentId);
        b.HasMany(x => x.EuropeanRoads).WithOne().HasForeignKey(x => x.RoadSegmentId);
        b.HasMany(x => x.NationalRoads).WithOne().HasForeignKey(x => x.RoadSegmentId);
        b.HasMany(x => x.NumberedRoads).WithOne().HasForeignKey(x => x.RoadSegmentId);
    }
}

public class RoadSegmentVersionRecordConfiguration : IEntityTypeConfiguration<RoadSegmentVersionRecord>
{
    public void Configure(EntityTypeBuilder<RoadSegmentVersionRecord> b)
    {
        b.ConfigureRoadSegment("road_segment_versions");
        b.HasKey(x => new { x.Position, x.Id });
        b.ConfigurePosition();
        b.ConfigureIsMigrated();

        b.HasMany(x => x.Lanes).WithOne().HasForeignKey(x => new { x.Position, x.RoadSegmentId });
        b.HasMany(x => x.Surfaces).WithOne().HasForeignKey(x => new { x.Position, x.RoadSegmentId });
        b.HasMany(x => x.Widths).WithOne().HasForeignKey(x => new { x.Position, x.RoadSegmentId });
        b.HasMany(x => x.EuropeanRoads).WithOne().HasForeignKey(x => new { x.Position, x.RoadSegmentId });
        b.HasMany(x => x.NationalRoads).WithOne().HasForeignKey(x => new { x.Position, x.RoadSegmentId });
        b.HasMany(x => x.NumberedRoads).WithOne().HasForeignKey(x => new { x.Position, x.RoadSegmentId });

        b.HasIndex(x => x.Id);
    }
}

internal static class RoadSegmentColumnsConfiguration
{
    public static void ConfigureRoadSegment<T>(this EntityTypeBuilder<T> b, string tableName)
        where T : RoadSegmentColumns
    {
        b.ConfigureIntegrationRecord(tableName);

        b.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        b.Property(x => x.Version).HasColumnName("version");
        b.Property(x => x.GeometryVersion).HasColumnName("geometry_version");
        b.Property(x => x.StartNodeId).HasColumnName("start_node_id");
        b.Property(x => x.EndNodeId).HasColumnName("end_node_id");
        b.Property(x => x.StatusId).HasColumnName("status_id");
        b.Property(x => x.StatusLabel).HasColumnName("status_label");
        b.Property(x => x.MethodId).HasColumnName("method_id");
        b.Property(x => x.MethodLabel).HasColumnName("method_label");
        b.Property(x => x.MorphologyId).HasColumnName("morphology_id");
        b.Property(x => x.MorphologyLabel).HasColumnName("morphology_label");
        b.Property(x => x.CategoryId).HasColumnName("category_id");
        b.Property(x => x.CategoryLabel).HasColumnName("category_label");
        b.Property(x => x.AccessRestrictionId).HasColumnName("access_restriction_id");
        b.Property(x => x.AccessRestrictionLabel).HasColumnName("access_restriction_label");
        b.Property(x => x.MaintainerId).HasColumnName("maintainer_id");
        b.Property(x => x.LeftSideStreetNameId).HasColumnName("left_side_street_name_id");
        b.Property(x => x.RightSideStreetNameId).HasColumnName("right_side_street_name_id");
        b.ConfigureGeometry();

        b.HasIndex(x => x.StartNodeId);
        b.HasIndex(x => x.EndNodeId);
        b.HasIndex(x => x.StatusId);
        b.HasIndex(x => x.MethodId);
        b.HasIndex(x => x.MorphologyId);
        b.HasIndex(x => x.CategoryId);
        b.HasIndex(x => x.MaintainerId);
        b.HasIndex(x => x.LeftSideStreetNameId);
        b.HasIndex(x => x.RightSideStreetNameId);
    }
}
