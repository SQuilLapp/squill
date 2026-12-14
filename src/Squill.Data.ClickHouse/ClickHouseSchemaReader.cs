using System.Globalization;
using Squill.Core;

namespace Squill.Data.ClickHouse;

/// <summary>Reads the tables, views, columns and data-skipping indexes of the connected database into a <see cref="SchemaSnapshot"/> from the <c>system</c> tables.</summary>
/// <remarks>No keys are mapped: a ClickHouse primary key is a sorting key and is not unique, and there are no foreign keys, routines or triggers.</remarks>
internal static class ClickHouseSchemaReader
{
    /// <summary>Reads the snapshot over an open connection.</summary>
    /// <param name="connection">An open connection to the database to describe.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>Every table, view and materialized view of the current database.</returns>
    public static async ValueTask<SchemaSnapshot> ReadAsync(IDatabaseConnection connection, CancellationToken cancellationToken)
    {
        // Filtered by database in SQL, never in memory: a server can hold thousands of tables elsewhere.
        var database = Text((await QueryAsync(connection, "SELECT currentDatabase()", cancellationToken))[0][0])!;
        var relations = await QueryAsync(connection, "SELECT name, engine, as_select FROM system.tables WHERE database = currentDatabase() AND NOT is_temporary ORDER BY name", cancellationToken);
        var columns = (await QueryAsync(connection, "SELECT table, name, type, default_kind, default_expression FROM system.columns WHERE database = currentDatabase() ORDER BY table, position", cancellationToken))
            .ToLookup(r => Text(r[0])!, r =>
            {
                var type = Text(r[2])!;
                var kind = Text(r[3]);
                var expression = Text(r[4]);
                // IsPrimaryKey stays false: the primary key is a sorting key, not unique, and the grid would believe rows can be addressed.
                return new ColumnDefinition(Text(r[1])!, type, type.StartsWith("Nullable(", StringComparison.Ordinal), false,
                    kind == "DEFAULT" && expression is { Length: > 0 } ? expression : null, false, kind is "MATERIALIZED" or "ALIAS");
            });
        var indexes = (await QueryAsync(connection, "SELECT table, name, expr FROM system.data_skipping_indices WHERE database = currentDatabase() ORDER BY table, name", cancellationToken))
            .ToLookup(r => Text(r[0])!, r => new IndexInfo(Text(r[1])!, false, [Text(r[2])!]));

        var tables = relations.Select(r =>
        {
            var name = Text(r[0])!;
            var kind = Text(r[1]) switch { "View" => TableKind.View, "MaterializedView" => TableKind.MaterializedView, _ => TableKind.Table };
            return new TableInfo(database, name, kind, columns[name].ToList(), indexes[name].ToList(), [], null, kind.IsViewLike() ? Text(r[2]) : null);
        }).ToList();
        return new SchemaSnapshot(database, tables);
    }

    private static async Task<List<object?[]>> QueryAsync(IDatabaseConnection connection, string sql, CancellationToken cancellationToken)
    {
        await using var reader = await connection.ExecuteAsync(sql, [], cancellationToken);
        return await reader.ReadAllAsync(100_000, cancellationToken);
    }

    private static string? Text(object? value) => Convert.ToString(value, CultureInfo.InvariantCulture);
}
