namespace RoadRegistry.IntegrationV1.Projections;

using System;
using System.Threading;
using System.Threading.Tasks;
using Be.Vlaanderen.Basisregisters.GrAr.Provenance;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Schema;
using Schema.Records;

internal static class IntegrationV1ProjectionExtensions
{
    // Upsert, not insert: a replay from before the projection-state position delivers a created event again. The moment
    // of creation is only set on a new row.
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

    // Without a row this fails, the same as in the projections of the Integration.ProjectionHost; those only let a removal
    // pass.
    public static async Task Update<T>(this IntegrationV1Context context, int id, ProvenanceData provenance, Action<T> write, ILogger? logger, CancellationToken ct, bool allowMissing = false)
        where T : IntegrationRecord
    {
        var record = await context.FindRecord<T>(id, ct);
        if (record is null)
        {
            if (await context.SkipBecauseMigrated<T>(id, logger, ct) || allowMissing)
            {
                return;
            }

            throw NotFound<T>(id);
        }

        write(record);
        record.SetVersion(provenance);
    }

    public static async Task MarkRemoved<T>(this IntegrationV1Context context, int id, ProvenanceData provenance, ILogger? logger, CancellationToken ct)
        where T : IntegrationRecord
    {
        await context.Update<T>(id, provenance, record => record.IsRemoved = true, logger, ct, allowMissing: true);
    }

    // Not flagged is_removed but gone: from here on the object is in integration_road_v2, or, when it was removed by the
    // inwinning, nowhere.
    public static async Task Delete<T>(this IntegrationV1Context context, int id, CancellationToken ct)
        where T : IntegrationRecord
    {
        var record = await context.FindRecord<T>(id, ct);
        if (record is not null)
        {
            context.Remove(record);
            await context.RememberMigrated<T>(id, ct);
        }
    }

    public static async Task RememberMigrated<T>(this IntegrationV1Context context, int id, CancellationToken ct)
        where T : IntegrationRecord
    {
        var objectType = MigratedObjectRecord.ObjectTypeOf<T>();
        if (await context.MigratedObjects.FindAsync([objectType, id], ct) is null)
        {
            context.MigratedObjects.Add(new MigratedObjectRecord { ObjectType = objectType, Id = id });
        }
    }

    // A V1 change to an object that is ingewonnen should not be possible. It is skipped, because the object is not here
    // anymore, and logged as an error so that it shows up on Slack.
    public static async Task<bool> SkipBecauseMigrated<T>(this IntegrationV1Context context, int id, ILogger? logger, CancellationToken ct)
        where T : IntegrationRecord
    {
        var objectType = MigratedObjectRecord.ObjectTypeOf<T>();
        if (await context.MigratedObjects.FindAsync([objectType, id], ct) is null)
        {
            return false;
        }

        logger?.LogError("A V1 change to {ObjectType} {ObjectId} is skipped in the V1 integration database, because it is already ingewonnen. This should not happen.", objectType, id);
        return true;
    }

    public static InvalidOperationException NotFound<T>(int id)
        where T : IntegrationRecord
    {
        return new InvalidOperationException($"{typeof(T).Name} with id {id} is not found in the V1 integration database.");
    }

    // What this batch deleted is still tracked, but is not there anymore.
    private static async Task<T?> FindRecord<T>(this IntegrationV1Context context, int id, CancellationToken ct)
        where T : IntegrationRecord
    {
        var record = await context.Set<T>().FindAsync([id], ct);
        return record is null || context.Entry(record).State == EntityState.Deleted ? null : record;
    }
}
