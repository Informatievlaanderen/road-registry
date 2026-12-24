namespace RoadRegistry.IntegrationV1.Schema.Records;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

// A row of a version table: what the row of an object looked like after one event. The position is the sequence number of
// that event in Marten.
public interface IVersionRecord
{
    long Position { get; set; }
}

// The version of an object with a history of its own. When the object is ingewonnen, or removed by an inwinning, it leaves
// the table of the current state but its history stays, closed by one more version that is flagged is_migrated.
public interface IMigratableVersionRecord : IVersionRecord
{
    bool IsMigrated { get; set; }
}

// A row of which a version is kept.
public interface IVersionedRecord
{
    IMigratableVersionRecord ToVersion(long position);
}

internal static class VersionRecordConfiguration
{
    public static void ConfigurePosition<T>(this EntityTypeBuilder<T> b)
        where T : class, IVersionRecord
    {
        b.Property(x => x.Position).HasColumnName("position").ValueGeneratedNever();
    }

    public static void ConfigureIsMigrated<T>(this EntityTypeBuilder<T> b)
        where T : class, IMigratableVersionRecord
    {
        b.Property(x => x.IsMigrated).HasColumnName("is_migrated").HasDefaultValue(false);
        b.HasIndex(x => x.IsMigrated);
    }
}
