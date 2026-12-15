namespace RoadRegistry.IntegrationV2.Projections;

using JasperFx.Events;
using RoadRegistry.Infrastructure.MartenDb.Projections;
using RoadRegistry.Organization.Events.V2;
using Schema;
using Schema.Records;

public class OrganizationIntegrationV2Projection : RunnerDbContextRoadNetworkChangesProjection<IntegrationV2Context>
{
    public OrganizationIntegrationV2Projection()
    {
        // An import carries no more than the name, so whatever else is known of the organization is left alone.
        When<IEvent<OrganizationWasImported>>((context, e, ct) =>
        {
            var code = e.Data.OrganizationId.ToString();
            return context.Organizations.Upsert(code, () => new OrganizationRecord { Code = code }, e.Data.Provenance,
                record => record.Name = e.Data.Name, ct);
        });

        When<IEvent<OrganizationWasCreated>>((context, e, ct) =>
        {
            var code = e.Data.OrganizationId.ToString();
            return context.Organizations.Upsert(code, () => new OrganizationRecord { Code = code }, e.Data.Provenance, record =>
            {
                record.Name = e.Data.Name;
                record.OvoCode = e.Data.OvoCode;
                record.KboNumber = e.Data.KboNumber;
            }, ct);
        });

        When<IEvent<OrganizationWasChanged>>((context, e, ct) =>
            context.Organizations.Update(e.Data.OrganizationId.ToString(), e.Data.Provenance, record =>
            {
                record.Name = e.Data.Name ?? record.Name;
                record.OvoCode = e.Data.OvoCode ?? record.OvoCode;
                record.KboNumber = e.Data.KboNumber ?? record.KboNumber;
                record.IsMaintainer = e.Data.IsMaintainer ?? record.IsMaintainer;
            }, ct));

        When<IEvent<OrganizationWasRemoved>>((context, e, ct) =>
            context.Organizations.MarkRemoved(e.Data.OrganizationId.ToString(), e.Data.Provenance, ct));
    }
}
