namespace RoadRegistry.IntegrationV1.Projections;

using System;
using System.Threading;
using System.Threading.Tasks;
using Be.Vlaanderen.Basisregisters.GrAr.Provenance;
using JasperFx.Events;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Schema;
using Schema.Records;

// Every event that changes a row also adds a version of it: a copy of the row as the event left it, at the position of
// the event.
internal static class IntegrationV1ProjectionExtensions
{
    // Upsert, not insert: a replay from before the projection-state position delivers a created event again. The moment
    // of creation is only set on a new row.
    public static async Task Upsert<T>(this IntegrationV1Context context, IEvent e, int id, Func<T> create, ProvenanceData provenance, Action<T> write, CancellationToken ct)
        where T : IntegrationRecord, IVersionedRecord
    {
        var set = context.Set<T>();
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
        context.AddVersion(e, record);
    }

    // Without a row this fails, the same as in the projections of the Integration.ProjectionHost; those only let a removal
    // pass.
    public static async Task Update<T>(this IntegrationV1Context context, IEvent e, int id, ProvenanceData provenance, Action<T> write, ILogger? logger, CancellationToken ct, bool allowMissing = false)
        where T : IntegrationRecord, IVersionedRecord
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
        context.AddVersion(e, record);
    }

    public static async Task MarkRemoved<T>(this IntegrationV1Context context, IEvent e, int id, ProvenanceData provenance, ILogger? logger, CancellationToken ct)
        where T : IntegrationRecord, IVersionedRecord
    {
        await context.Update<T>(e, id, provenance, record => record.IsRemoved = true, logger, ct, allowMissing: true);
    }

    // Not flagged is_removed but gone: from here on the object is in integration_road_v2, or, when it was removed by the
    // inwinning, nowhere. Its versions stay.
    public static async Task Delete<T>(this IntegrationV1Context context, IEvent e, int id, ProvenanceData provenance, bool isRemoved, CancellationToken ct)
        where T : IntegrationRecord, IVersionedRecord
    {
        var record = await context.FindRecord<T>(id, ct);
        if (record is not null)
        {
            context.AddMigratedVersion(e, record, provenance, isRemoved);
            context.Remove(record);
            await context.RememberMigrated<T>(id, ct);
        }
    }

    public static void AddVersion<T>(this IntegrationV1Context context, IEvent e, T record)
        where T : IntegrationRecord, IVersionedRecord
    {
        context.Add(record.ToVersion(e.Sequence));
    }

    // The last version of an object here: the row as it was, flagged is_migrated, and is_removed when the object did not
    // go on to V2. The moment and the organization are those of the event that took it away.
    public static void AddMigratedVersion<T>(this IntegrationV1Context context, IEvent e, T record, ProvenanceData provenance, bool isRemoved)
        where T : IntegrationRecord, IVersionedRecord
    {
        var version = record.ToVersion(e.Sequence);
        version.IsMigrated = true;

        var row = (IntegrationRecord)version;
        row.IsRemoved = row.IsRemoved || isRemoved;
        row.SetVersion(provenance);

        context.Add(version);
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
