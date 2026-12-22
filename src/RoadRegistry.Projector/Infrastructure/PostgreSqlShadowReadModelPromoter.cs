namespace RoadRegistry.Projector.Infrastructure;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Npgsql;

// Makes the shadow read model the live one in PostgreSQL, when asked to through POST projections/{id}/promote. What is
// asked of the shadow before that, and the Marten half afterwards, are those of ShadowReadModelPromoter.
//
// The tables are not moved, as they are in SQL Server: the live tables are emptied and filled from the shadow ones, in
// one transaction. A table that is dropped takes the views standing on it and what was granted on it with it, and in
// PostgreSQL a view cannot be pointed at another table; a table that is emptied keeps all of that, and its indexes. What
// it costs is the copy, during which whoever reads the live tables waits: they see the old rows or the new ones, never
// none or half.
//
// The copy is by column name, read from the catalog, so both schemas have to hold the same tables with the same columns.
// A shadow that was created by another version of the model is refused rather than copied in part.
public sealed class PostgreSqlShadowReadModelPromoter : IShadowReadModelPromoter
{
    internal const string ProjectionStatesTable = "ProjectionStates";

    // How long the swap waits for whoever is reading the live tables, before it gives up with nothing changed.
    private static readonly TimeSpan LockTimeout = TimeSpan.FromMinutes(1);

    private readonly ShadowReadModel _readModel;
    private readonly bool _shadowEnabled;
    private readonly string _connectionString;
    private readonly string _martenConnectionString;
    private readonly ILogger<PostgreSqlShadowReadModelPromoter> _logger;

    public PostgreSqlShadowReadModelPromoter(
        ShadowReadModel readModel,
        bool shadowEnabled,
        string connectionString,
        string martenConnectionString,
        ILogger<PostgreSqlShadowReadModelPromoter> logger)
    {
        _readModel = readModel;
        _shadowEnabled = shadowEnabled;
        _connectionString = connectionString;
        _martenConnectionString = martenConnectionString;
        _logger = logger;
    }

    public ShadowReadModel ReadModel => _readModel;

    // A shadow schema that is still there means no swap happened since; the marker can only be left by one.
    public async Task<bool> IsPromotionPendingAsync(CancellationToken cancellationToken)
    {
        await using var sql = await OpenAsync(cancellationToken);

        if ((await ReadTablesAsync(sql, _readModel.ShadowSchema, cancellationToken)).Count > 0)
        {
            return false;
        }

        return await ReadPositionAsync(sql, _readModel.LiveSchema, _readModel.ShadowProjectionName, cancellationToken) is not null;
    }

    public async Task<bool> FinishPendingPromotionAsync(CancellationToken cancellationToken)
    {
        if (!await IsPromotionPendingAsync(cancellationToken))
        {
            return false;
        }

        _logger.LogWarning("The {ReadModel} shadow read model was promoted, but its Marten progressions were not moved yet; finishing that now.", _readModel.Name);

        await ShadowReadModelPromoter.PromoteMartenProgressionsAsync(_martenConnectionString, _readModel, cancellationToken);
        await RemoveMarkerAsync(cancellationToken);

        _logger.LogWarning("The {ReadModel} shadow read model is now the live one.", _readModel.Name);
        return true;
    }

    public async Task<ShadowReadModelPromoter.PromotionDecision> DecideAsync(CancellationToken cancellationToken)
    {
        await using var sql = await OpenAsync(cancellationToken);

        var shadowTables = await ReadTablesAsync(sql, _readModel.ShadowSchema, cancellationToken);
        var shadowPosition = shadowTables.Count > 0
            ? await ReadPositionAsync(sql, _readModel.ShadowSchema, _readModel.ShadowProjectionName, cancellationToken)
            : null;
        var shadowSequence = await ShadowReadModelPromoter.ReadShardProgressionAsync(_martenConnectionString, _readModel.ShadowShardName, cancellationToken);

        var decision = ShadowReadModelPromoter.Decide(_shadowEnabled, shadowTables.Count, shadowPosition, shadowSequence);
        if (!decision.Promote)
        {
            return decision;
        }

        var difference = FindDifference(await ReadTablesAsync(sql, _readModel.LiveSchema, cancellationToken), shadowTables, _readModel.MigrationsHistoryTable);
        return difference is null ? decision : ShadowReadModelPromoter.PromotionDecision.Refuse(difference);
    }

    public async Task<string> PromoteAndDescribeAsync(CancellationToken cancellationToken)
    {
        _logger.LogWarning("Promoting the {ReadModel} shadow read model in {ShadowSchema} to {LiveSchema}.",
            _readModel.Name, _readModel.ShadowSchema, _readModel.LiveSchema);

        var (tables, rows) = await SwapAsync(cancellationToken);
        await ShadowReadModelPromoter.PromoteMartenProgressionsAsync(_martenConnectionString, _readModel, cancellationToken);
        await RemoveMarkerAsync(cancellationToken);

        _logger.LogWarning("The {ReadModel} shadow read model is now the live one.", _readModel.Name);
        return $"The {_readModel.Name} shadow read model is now the live one: {tables} table(s) in [{_readModel.LiveSchema}] were emptied and filled with the {rows} row(s) of [{_readModel.ShadowSchema}].";
    }

    private async Task<(int Tables, long Rows)> SwapAsync(CancellationToken cancellationToken)
    {
        await using var sql = await OpenAsync(cancellationToken);

        var liveTables = await ReadTablesAsync(sql, _readModel.LiveSchema, cancellationToken);
        var shadowTables = await ReadTablesAsync(sql, _readModel.ShadowSchema, cancellationToken);

        // Asked before in DecideAsync; again here, because this is where it would go wrong.
        var difference = FindDifference(liveTables, shadowTables, _readModel.MigrationsHistoryTable);
        if (difference is not null)
        {
            throw new InvalidOperationException(difference);
        }

        var states = shadowTables.Single(x => x.Name == ProjectionStatesTable);
        var tables = OrderForCopy(
            shadowTables.Where(x => x.Name != ProjectionStatesTable).ToList(),
            await ReadReferencesAsync(sql, _readModel.LiveSchema, cancellationToken));

        long rows = 0;
        await using (var transaction = await sql.BeginTransactionAsync(cancellationToken))
        {
            await ExecuteAsync(sql, transaction, $"SET LOCAL lock_timeout = {(long)LockTimeout.TotalMilliseconds};", cancellationToken);

            if (tables.Count > 0)
            {
                // One statement: a table another one refers to is only truncated along with that one.
                await ExecuteAsync(sql, transaction, $"TRUNCATE TABLE {string.Join(", ", tables.Select(table => Live(table.Name)))};", cancellationToken);
            }

            foreach (var table in tables)
            {
                rows += await ExecuteAsync(sql, transaction, table.CopyScript(_readModel.ShadowSchema, _readModel.LiveSchema), cancellationToken);

                // The identity continues after what was copied, not after what was there.
                foreach (var column in table.Columns.Where(x => x.IsIdentity))
                {
                    await ExecuteAsync(sql, transaction,
                        $"SELECT setval(pg_get_serial_sequence(@table, @column), (SELECT max({Quote(column.Name)}) FROM {Live(table.Name)}));",
                        cancellationToken, ("table", Live(table.Name)), ("column", column.Name));
                }
            }

            // The position the live projection continues from: the shadow's, under the live projection's name. The
            // shadow's own row comes along, as the marker that the Marten half is still to do.
            var columns = string.Join(", ", states.Columns.Select(x => Quote(x.Name)));
            var renamed = string.Join(", ", states.Columns.Select(x => x.Name == "Name" ? "@live" : Quote(x.Name)));
            await ExecuteAsync(sql, transaction, $@"
DELETE FROM {Live(ProjectionStatesTable)} WHERE ""Name"" IN (@live, @shadow);
INSERT INTO {Live(ProjectionStatesTable)} ({columns}) SELECT {columns} FROM {Shadow(ProjectionStatesTable)} WHERE ""Name"" = @shadow;
INSERT INTO {Live(ProjectionStatesTable)} ({columns}) SELECT {renamed} FROM {Shadow(ProjectionStatesTable)} WHERE ""Name"" = @shadow;",
                cancellationToken, ("live", _readModel.LiveProjectionName), ("shadow", _readModel.ShadowProjectionName));

            await ExecuteAsync(sql, transaction, $"DROP SCHEMA {Quote(_readModel.ShadowSchema)} CASCADE;", cancellationToken);

            await transaction.CommitAsync(cancellationToken);
        }

        // The planner knows nothing about the rows that were just put there until the autovacuum gets to them.
        foreach (var table in tables)
        {
            await ExecuteAsync(sql, null, $"ANALYZE {Live(table.Name)};", cancellationToken);
        }

        _logger.LogWarning("Emptied {Tables} table(s) of {LiveSchema} and filled them with the {Rows} row(s) of {ShadowSchema}.",
            tables.Count, _readModel.LiveSchema, rows, _readModel.ShadowSchema);

        return (tables.Count, rows);
    }

    // What stands in the way of copying one schema into the other, or nothing.
    internal static string? FindDifference(IReadOnlyCollection<Table> liveTables, IReadOnlyCollection<Table> shadowTables, string migrationsHistoryTable)
    {
        const string advice = "the shadow read model was created by another version of the model, so it has to be dropped and built again.";

        var live = liveTables.ToDictionary(x => x.Name);
        foreach (var shadowTable in shadowTables)
        {
            if (!live.TryGetValue(shadowTable.Name, out var liveTable))
            {
                return $"table {shadowTable.Name} is in the shadow schema and not in the live one; {advice}";
            }

            if (!liveTable.Columns.OrderBy(x => x.Name).SequenceEqual(shadowTable.Columns.OrderBy(x => x.Name)))
            {
                return $"table {shadowTable.Name} does not have the same columns in the shadow schema as in the live one; {advice}";
            }
        }

        var missing = liveTables.FirstOrDefault(x => x.Name != migrationsHistoryTable && shadowTables.All(shadowTable => shadowTable.Name != x.Name));
        return missing is null
            ? null
            : $"table {missing.Name} is in the live schema and not in the shadow one; {advice}";
    }

    // A table after the tables it refers to, so no row is copied before the one it points at.
    internal static IReadOnlyList<Table> OrderForCopy(IReadOnlyCollection<Table> tables, IReadOnlyCollection<(string Table, string RefersTo)> references)
    {
        var ordered = new List<Table>();
        var remaining = tables.OrderBy(x => x.Name).ToList();

        while (remaining.Count > 0)
        {
            var next = remaining.FirstOrDefault(table => !references.Any(reference =>
                               reference.Table == table.Name
                               && reference.RefersTo != table.Name
                               && remaining.Any(x => x.Name == reference.RefersTo)))
                       // Tables that refer to each other: PostgreSQL says so when the copy gets there.
                       ?? remaining[0];

            ordered.Add(next);
            remaining.Remove(next);
        }

        return ordered;
    }

    private string Live(string table) => $"{Quote(_readModel.LiveSchema)}.{Quote(table)}";
    private string Shadow(string table) => $"{Quote(_readModel.ShadowSchema)}.{Quote(table)}";

    private async Task RemoveMarkerAsync(CancellationToken cancellationToken)
    {
        await using var sql = await OpenAsync(cancellationToken);
        await ExecuteAsync(sql, null, $@"DELETE FROM {Live(ProjectionStatesTable)} WHERE ""Name"" = @shadow;",
            cancellationToken, ("shadow", _readModel.ShadowProjectionName));
    }

    private async Task<NpgsqlConnection> OpenAsync(CancellationToken cancellationToken)
    {
        var sql = new NpgsqlConnection(_connectionString);
        try
        {
            await sql.OpenAsync(cancellationToken);
            return sql;
        }
        catch
        {
            await sql.DisposeAsync();
            throw;
        }
    }

    private static async Task<long?> ReadPositionAsync(NpgsqlConnection sql, string schema, string projectionName, CancellationToken cancellationToken)
    {
        var table = $"{Quote(schema)}.{Quote(ProjectionStatesTable)}";

        await using (var exists = new NpgsqlCommand("SELECT to_regclass(@table) IS NOT NULL;", sql))
        {
            exists.Parameters.AddWithValue("table", table);
            if (await exists.ExecuteScalarAsync(cancellationToken) is not true)
            {
                return null;
            }
        }

        await using var command = new NpgsqlCommand($@"SELECT ""Position"" FROM {table} WHERE ""Name"" = @name;", sql);
        command.Parameters.AddWithValue("name", projectionName);

        var position = await command.ExecuteScalarAsync(cancellationToken);
        return position is null or DBNull ? null : Convert.ToInt64(position);
    }

    // The tables of a schema with their columns, as they are in the database.
    private static async Task<IReadOnlyList<Table>> ReadTablesAsync(NpgsqlConnection sql, string schema, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(@"
SELECT c.relname, a.attname, format_type(a.atttypid, a.atttypmod), a.attgenerated <> '', a.attidentity <> ''
FROM pg_class c
JOIN pg_namespace n ON n.oid = c.relnamespace
JOIN pg_attribute a ON a.attrelid = c.oid AND a.attnum > 0 AND NOT a.attisdropped
WHERE n.nspname = @schema AND c.relkind = 'r'
ORDER BY c.relname, a.attnum;", sql);
        command.Parameters.AddWithValue("schema", schema);

        var tables = new List<Table>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var name = reader.GetString(0);
            if (tables.Count == 0 || tables[^1].Name != name)
            {
                tables.Add(new Table(name));
            }

            tables[^1].Columns.Add(new Column(reader.GetString(1), reader.GetString(2), reader.GetBoolean(3), reader.GetBoolean(4)));
        }

        return tables;
    }

    // The foreign keys between the tables of a schema.
    private static async Task<IReadOnlyList<(string Table, string RefersTo)>> ReadReferencesAsync(NpgsqlConnection sql, string schema, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(@"
SELECT referring.relname, referred.relname
FROM pg_constraint k
JOIN pg_class referring ON referring.oid = k.conrelid
JOIN pg_class referred ON referred.oid = k.confrelid
JOIN pg_namespace n ON n.oid = referring.relnamespace AND n.oid = referred.relnamespace
WHERE k.contype = 'f' AND n.nspname = @schema;", sql);
        command.Parameters.AddWithValue("schema", schema);

        var references = new List<(string, string)>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            references.Add((reader.GetString(0), reader.GetString(1)));
        }

        return references;
    }

    // Without a time-out of its own: copying a read model takes as long as it takes.
    private static async Task<int> ExecuteAsync(
        NpgsqlConnection sql,
        NpgsqlTransaction? transaction,
        string commandText,
        CancellationToken cancellationToken,
        params (string Name, object Value)[] parameters)
    {
        await using var command = new NpgsqlCommand(commandText, sql, transaction);
        command.CommandTimeout = 0;
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        return await command.ExecuteNonQueryAsync(cancellationToken);
    }

    internal static string Quote(string identifier)
    {
        return $"\"{identifier.Replace("\"", "\"\"")}\"";
    }

    internal sealed record Column(string Name, string Type, bool IsGenerated, bool IsIdentity);

    internal sealed class Table(string name)
    {
        public string Name { get; } = name;
        public List<Column> Columns { get; } = [];

        // A generated column is computed again where it lands; an identity column keeps the value it had.
        public string CopyScript(string fromSchema, string toSchema)
        {
            var columns = string.Join(", ", Columns.Where(x => !x.IsGenerated).Select(x => Quote(x.Name)));
            var overriding = Columns.Any(x => x.IsIdentity) ? " OVERRIDING SYSTEM VALUE" : string.Empty;

            return $"INSERT INTO {Quote(toSchema)}.{Quote(Name)} ({columns}){overriding} SELECT {columns} FROM {Quote(fromSchema)}.{Quote(Name)};";
        }
    }
}
