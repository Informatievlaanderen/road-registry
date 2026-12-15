namespace RoadRegistry.IntegrationV2.Projections;

using System;
using System.Threading;
using System.Threading.Tasks;
using Be.Vlaanderen.Basisregisters.GrAr.Provenance;
using Microsoft.EntityFrameworkCore;
using Schema.Records;

internal static class IntegrationV2ProjectionExtensions
{
    // Upsert, not insert: a replay from before the projection-state position delivers a created event again. The moment
    // of creation is only set on a new row. An object that is created, or collected again, is not removed (anymore).
    public static async Task Upsert<T>(this DbSet<T> set, object id, Func<T> create, ProvenanceData provenance, Action<T> write, CancellationToken ct)
        where T : IntegrationRecord
    {
        var record = await set.FindAsync([id], ct);
        if (record is null)
        {
            record = create();
            record.SetCreatedOn(provenance);
            set.Add(record);
        }

        record.IsRemoved = false;
        write(record);
        record.SetVersion(provenance);
    }

    public static async Task Update<T>(this DbSet<T> set, object id, ProvenanceData provenance, Action<T> write, CancellationToken ct)
        where T : IntegrationRecord
    {
        var record = await set.FindAsync([id], ct);
        if (record is null)
        {
            return;
        }

        write(record);
        record.SetVersion(provenance);
    }

    public static Task MarkRemoved<T>(this DbSet<T> set, object id, ProvenanceData provenance, CancellationToken ct)
        where T : IntegrationRecord
    {
        return set.Update(id, provenance, record => record.IsRemoved = true, ct);
    }
}
