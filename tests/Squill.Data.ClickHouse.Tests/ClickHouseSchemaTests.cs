using Squill.Core;
using Xunit;

namespace Squill.Data.ClickHouse.Tests;

/// <summary>Schema reading against a real ClickHouse server; runs only with <c>SQUILL_DOCKER_TESTS=1</c>.</summary>
public sealed class ClickHouseSchemaTests(ClickHouseFixture server) : IClassFixture<ClickHouseFixture>
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact(Skip = DockerGate.SkipReason, SkipUnless = nameof(DockerGate.Enabled), SkipType = typeof(DockerGate))]
    public async Task ReadSchema_ReturnsTablesColumnsViewsAndSkippingIndexes()
    {
        await using var connection = await server.OpenAsync();
        foreach (var sql in new[]
        {
            "CREATE TABLE schema_t (id UInt64, name Nullable(String), tag LowCardinality(String), price Decimal(18,3), at DateTime64(3), nums Array(Int32), n Int32 DEFAULT 7, doubled Int32 MATERIALIZED n * 2, INDEX ix_name name TYPE bloom_filter GRANULARITY 1) ENGINE = MergeTree ORDER BY id",
            "CREATE VIEW schema_v AS SELECT id, name FROM schema_t",
            "CREATE MATERIALIZED VIEW schema_mv ENGINE = MergeTree ORDER BY id AS SELECT id FROM schema_t",
        })
        {
            await using var r = await connection.ExecuteAsync(sql, [], Token);
            await r.ReadAllAsync(1, Token);
        }

        var snapshot = await connection.ReadSchemaAsync(Token);

        Assert.Equal("default", snapshot.DefaultSchema);
        var table = Assert.Single(snapshot.Tables, t => t.Name == "schema_t");
        Assert.Equal(TableKind.Table, table.Kind);
        Assert.Null(table.PrimaryKeyName);
        Assert.Equal(["id", "name", "tag", "price", "at", "nums", "n", "doubled"], table.Columns.Select(c => c.Name));
        Assert.All(snapshot.Tables.SelectMany(t => t.Columns), c => Assert.False(c.IsPrimaryKey));
        Assert.Equal(["UInt64", "Nullable(String)", "LowCardinality(String)", "Decimal(18, 3)", "DateTime64(3)", "Array(Int32)", "Int32", "Int32"], table.Columns.Select(c => c.DataType));
        Assert.Equal([false, true, false, false, false, false, false, false], table.Columns.Select(c => c.IsNullable));
        Assert.Equal("7", table.Columns[6].DefaultExpression);
        Assert.True(table.Columns[7].IsGenerated);
        Assert.False(table.Columns[6].IsGenerated);
        var index = Assert.Single(table.Indexes);
        Assert.Equal("ix_name", index.Name);
        Assert.False(index.IsUnique);
        Assert.Equal(["name"], index.Columns);

        var view = Assert.Single(snapshot.Tables, t => t.Name == "schema_v");
        Assert.Equal(TableKind.View, view.Kind);
        Assert.Contains("schema_t", view.Definition, StringComparison.Ordinal);
        Assert.Equal(TableKind.MaterializedView, Assert.Single(snapshot.Tables, t => t.Name == "schema_mv").Kind);
    }
}
