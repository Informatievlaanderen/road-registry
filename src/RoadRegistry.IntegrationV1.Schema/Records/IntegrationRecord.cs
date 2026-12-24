namespace RoadRegistry.IntegrationV1.Schema.Records;

using System;
using BackOffice;
using Be.Vlaanderen.Basisregisters.GrAr.Common;
using Be.Vlaanderen.Basisregisters.GrAr.Provenance;
using Be.Vlaanderen.Basisregisters.Utilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using NodaTime;

// What every table keeps about its rows. A removed object keeps its row, flagged is_removed, with the values it had.
public abstract class IntegrationRecord
{
    public bool IsRemoved { get; set; }

    // The organization that made the last change, not the one that maintains the object.
    public string? OrganizationId { get; set; }

    public string VersionAsString { get; private set; } = null!;
    public DateTimeOffset VersionTimestamp { get; private set; }
    public string CreatedOnAsString { get; private set; } = null!;
    public DateTimeOffset CreatedOnTimestamp { get; private set; }

    public void SetCreatedOn(ProvenanceData provenance) => SetCreatedOn(provenance.Timestamp);

    public void SetCreatedOn(Instant timestamp)
    {
        CreatedOnTimestamp = timestamp.ToDateTimeOffset();
        CreatedOnAsString = ToBelgianString(timestamp);
    }

    public void SetVersion(ProvenanceData provenance) => SetVersion(provenance.Timestamp, provenance.Operator);

    public void SetVersion(Instant timestamp, string? organizationId)
    {
        VersionTimestamp = timestamp.ToDateTimeOffset();
        VersionAsString = ToBelgianString(timestamp);
        OrganizationId = organizationId;
    }

    // For the copy a version table keeps of a row: everything the row has, written to a row of the other table.
    public T CopyInto<T>(T target)
        where T : IntegrationRecord
    {
        CopyTo(target);
        return target;
    }

    protected virtual void CopyTo(IntegrationRecord target)
    {
        target.IsRemoved = IsRemoved;
        target.OrganizationId = OrganizationId;
        target.VersionAsString = VersionAsString;
        target.VersionTimestamp = VersionTimestamp;
        target.CreatedOnAsString = CreatedOnAsString;
        target.CreatedOnTimestamp = CreatedOnTimestamp;
    }

    private static string ToBelgianString(Instant timestamp)
    {
        return new Rfc3339SerializableDateTimeOffset(timestamp.ToBelgianDateTimeOffset()).ToString();
    }
}

public static class IntegrationRecordConfiguration
{
    // Stored in Lambert 72. The column enforces it: one geometry in another SRID makes every spatial query over the table
    // fail (GAWR-7880).
    public const string GeometryColumnType = "geometry(Geometry,31370)";

    public static void ConfigureIntegrationRecord<T>(this EntityTypeBuilder<T> b, string tableName)
        where T : IntegrationRecord
    {
        b.ToTable(tableName, WellKnownSchemas.IntegrationV1Schema);

        b.Property(x => x.IsRemoved).HasColumnName("is_removed").HasDefaultValue(false);
        b.Property(x => x.OrganizationId).HasColumnName("organization_id");
        b.Property(x => x.VersionAsString).HasColumnName("version_as_string");
        b.Property(x => x.VersionTimestamp).HasColumnName("version_timestamp");
        b.Property(x => x.CreatedOnAsString).HasColumnName("created_on_as_string");
        b.Property(x => x.CreatedOnTimestamp).HasColumnName("created_on_timestamp");

        b.HasIndex(x => x.IsRemoved);
        b.HasIndex(x => x.VersionTimestamp);
    }
}
