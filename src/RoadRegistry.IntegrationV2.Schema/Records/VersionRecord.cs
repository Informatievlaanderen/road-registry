namespace RoadRegistry.IntegrationV2.Schema.Records;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

// A row of a version table: what the row of an object looked like after one event. The position is the sequence number of
// that event in Marten.
public interface IVersionRecord
{
    long Position { get; set; }
}

// A row of which a version is kept.
public interface IVersionedRecord
{
    IVersionRecord ToVersion(long position);
}

internal static class VersionRecordConfiguration
{
    public static void ConfigurePosition<T>(this EntityTypeBuilder<T> b)
        where T : class, IVersionRecord
    {
        b.Property(x => x.Position).HasColumnName("position").ValueGeneratedNever();
    }
}
