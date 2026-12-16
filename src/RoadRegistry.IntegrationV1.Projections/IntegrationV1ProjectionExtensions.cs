namespace RoadRegistry.IntegrationV1.Projections;

using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using RoadRegistry.IntegrationV2.Schema.Records;

internal static class IntegrationV1ProjectionExtensions
{
    // Not flagged is_removed but gone: from here on the object is in integration_road_v2, or, when it was removed by the
    // inwinning, nowhere.
    public static async Task Delete<T>(this DbSet<T> set, object id, CancellationToken ct)
        where T : IntegrationRecord
    {
        var record = await set.FindAsync([id], ct);
        if (record is not null)
        {
            set.Remove(record);
        }
    }
}
