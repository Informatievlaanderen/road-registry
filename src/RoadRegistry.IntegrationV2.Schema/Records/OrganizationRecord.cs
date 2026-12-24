namespace RoadRegistry.IntegrationV2.Schema.Records;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

// What the current state and a version of an organization have in common.
public abstract class OrganizationColumns : IntegrationRecord
{
    public required string Code { get; set; }
    public string? Name { get; set; }
    public string? OvoCode { get; set; }
    public string? KboNumber { get; set; }
    public bool IsMaintainer { get; set; }

    protected override void CopyTo(IntegrationRecord target)
    {
        base.CopyTo(target);

        var organization = (OrganizationColumns)target;
        organization.Name = Name;
        organization.OvoCode = OvoCode;
        organization.KboNumber = KboNumber;
        organization.IsMaintainer = IsMaintainer;
    }
}

public class OrganizationRecord : OrganizationColumns, IVersionedRecord
{
    public IVersionRecord ToVersion(long position)
    {
        return CopyInto(new OrganizationVersionRecord { Position = position, Code = Code });
    }
}

public class OrganizationVersionRecord : OrganizationColumns, IVersionRecord
{
    public long Position { get; set; }
}

public class OrganizationRecordConfiguration : IEntityTypeConfiguration<OrganizationRecord>
{
    public void Configure(EntityTypeBuilder<OrganizationRecord> b)
    {
        b.ConfigureOrganization("organization_latest_items");
        b.HasKey(x => x.Code);
    }
}

public class OrganizationVersionRecordConfiguration : IEntityTypeConfiguration<OrganizationVersionRecord>
{
    public void Configure(EntityTypeBuilder<OrganizationVersionRecord> b)
    {
        b.ConfigureOrganization("organization_versions");
        b.HasKey(x => new { x.Position, x.Code });
        b.ConfigurePosition();

        b.HasIndex(x => x.Code);
    }
}

internal static class OrganizationColumnsConfiguration
{
    public static void ConfigureOrganization<T>(this EntityTypeBuilder<T> b, string tableName)
        where T : OrganizationColumns
    {
        b.ConfigureIntegrationRecord(tableName);

        b.Property(x => x.Code).HasColumnName("code");
        b.Property(x => x.Name).HasColumnName("name");
        b.Property(x => x.OvoCode).HasColumnName("ovo_code");
        b.Property(x => x.KboNumber).HasColumnName("kbo_number");
        b.Property(x => x.IsMaintainer).HasColumnName("is_maintainer").HasDefaultValue(false);

        b.HasIndex(x => x.OvoCode);
        b.HasIndex(x => x.IsMaintainer);
    }
}
