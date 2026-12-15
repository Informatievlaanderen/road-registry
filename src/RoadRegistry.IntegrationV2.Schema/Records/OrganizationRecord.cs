namespace RoadRegistry.IntegrationV2.Schema.Records;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

public class OrganizationRecord : IntegrationRecord
{
    public required string Code { get; set; }
    public string? Name { get; set; }
    public string? OvoCode { get; set; }
    public string? KboNumber { get; set; }
    public bool IsMaintainer { get; set; }
}

public class OrganizationRecordConfiguration : IEntityTypeConfiguration<OrganizationRecord>
{
    public void Configure(EntityTypeBuilder<OrganizationRecord> b)
    {
        b.ConfigureIntegrationRecord("organization_latest_items_v2");
        b.HasKey(x => x.Code);

        b.Property(x => x.Code).HasColumnName("code");
        b.Property(x => x.Name).HasColumnName("name");
        b.Property(x => x.OvoCode).HasColumnName("ovo_code");
        b.Property(x => x.KboNumber).HasColumnName("kbo_number");
        b.Property(x => x.IsMaintainer).HasColumnName("is_maintainer").HasDefaultValue(false);

        b.HasIndex(x => x.OvoCode);
        b.HasIndex(x => x.IsMaintainer);
    }
}
