using Squill.Data.RoundTrip;
using Xunit;

namespace Squill.Data.ClickHouse.Tests;

/// <summary>The connection against a real ClickHouse server; runs only with <c>SQUILL_DOCKER_TESTS=1</c>.</summary>
public sealed class ClickHouseConnectionTests(ClickHouseFixture server) : IClassFixture<ClickHouseFixture>
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static async Task<List<object?[]>> QueryAsync(ClickHouseDatabaseConnection connection, string sql, params QueryParameter[] parameters)
    {
        await using var reader = await connection.ExecuteAsync(sql, parameters, Token);
        return await reader.ReadAllAsync(1000, Token);
    }

    [Fact(Skip = DockerGate.SkipReason, SkipUnless = nameof(DockerGate.Enabled), SkipType = typeof(DockerGate))]
    public async Task Open_ReadsTheServerVersion()
    {
        await using var connection = await server.OpenAsync();

        Assert.Matches(@"^\d+\.\d+", connection.ServerVersion);
    }

    [Fact(Skip = DockerGate.SkipReason, SkipUnless = nameof(DockerGate.Enabled), SkipType = typeof(DockerGate))]
    public async Task Execute_TypedSelect_ReturnsConvertedValuesAndTypeNames()
    {
        await using var connection = await server.OpenAsync();
        await using var reader = await connection.ExecuteAsync(
            "SELECT number, toString(number), toDecimal64(number + 0.5, 3), toDateTime64('2026-01-02 03:04:05.678', 3, 'UTC'), toNullable(toUInt8(1)), CAST(NULL AS Nullable(UInt8)), [1, 2], (1, 'a'), map('k', 1) FROM system.numbers LIMIT 2", [], Token);
        var rows = await reader.ReadAllAsync(10, Token);

        Assert.Equal(["UInt64", "String", "Decimal64(3)"], reader.Columns.Take(3).Select(c => c.DataTypeName));
        Assert.StartsWith("DateTime64(3", reader.Columns[3].DataTypeName, StringComparison.Ordinal);
        Assert.Equal(2, rows.Count);
        Assert.Equal(1UL, rows[1][0]);
        Assert.Equal("1", rows[1][1]);
        Assert.Equal(1.5m, rows[1][2]);
        Assert.Equal(new DateTime(2026, 1, 2, 3, 4, 5, 678), ((DateTime)rows[0][3]!).ToUniversalTime());
        Assert.Equal((byte)1, rows[0][4]);
        Assert.Null(rows[0][5]);
        Assert.Equal("[1, 2]", rows[0][6]);
        Assert.Equal("(1, 'a')", rows[0][7]);
        Assert.Equal("{'k': 1}", rows[0][8]);
    }

    [Fact(Skip = DockerGate.SkipReason, SkipUnless = nameof(DockerGate.Enabled), SkipType = typeof(DockerGate))]
    public async Task Execute_SelectWithFormatClause_StillReturnsRows()
    {
        await using var connection = await server.OpenAsync();

        var row = Assert.Single(await QueryAsync(connection, "select 1 as n format JSON"));

        Assert.Equal((byte)1, row[0]);
    }

    [Fact(Skip = DockerGate.SkipReason, SkipUnless = nameof(DockerGate.Enabled), SkipType = typeof(DockerGate))]
    public async Task Execute_Parameters_AreBoundByType()
    {
        await using var connection = await server.OpenAsync();

        var row = Assert.Single(await QueryAsync(connection, "SELECT @s, @n, @d, @z, '@other'", new("s", "it's"), new("n", 42L), new("d", 1.25m), new("z", null)));

        Assert.Equal("it's", row[0]);
        Assert.Equal(42L, row[1]);
        Assert.Equal(1.25m, row[2]);
        Assert.Null(row[3]);
        Assert.Equal("@other", row[4]);
    }

    [Fact(Skip = DockerGate.SkipReason, SkipUnless = nameof(DockerGate.Enabled), SkipType = typeof(DockerGate))]
    public async Task Execute_HundredThousandRows_StreamInBatches()
    {
        await using var connection = await server.OpenAsync();
        await using var reader = await connection.ExecuteAsync("SELECT number FROM system.numbers LIMIT 100000", [], Token);

        long count = 0;
        var batches = 0;
        while (await reader.ReadBatchAsync(1000, Token) is { } batch)
        {
            count += batch.Length;
            batches++;
        }

        Assert.Equal(100000, count);
        Assert.Equal(100, batches);
    }

    [Fact(Skip = DockerGate.SkipReason, SkipUnless = nameof(DockerGate.Enabled), SkipType = typeof(DockerGate))]
    public async Task Execute_Insert_ReportsTheWrittenRows()
    {
        await using var connection = await server.OpenAsync();
        await QueryAsync(connection, "create table if not exists ra_t (id integer primary key, name varchar(50))");
        try
        {
            await using var reader = await connection.ExecuteAsync("insert into ra_t values (1, 'a'), (2, 'b'), (3, 'c')", [], Token);
            while (await reader.ReadBatchAsync(100, Token) is not null) { }

            Assert.Equal(3, reader.RecordsAffected);
        }
        finally
        {
            await QueryAsync(connection, "drop table ra_t");
        }
    }

    [Fact(Skip = DockerGate.SkipReason, SkipUnless = nameof(DockerGate.Enabled), SkipType = typeof(DockerGate))]
    public async Task ListDatabases_HidesSystemOnes()
    {
        await using var connection = await server.OpenAsync();

        var names = await connection.ListDatabasesAsync(Token);

        Assert.Contains("default", names);
        Assert.DoesNotContain("system", names);
        Assert.DoesNotContain("INFORMATION_SCHEMA", names);
    }

    [Fact(Skip = DockerGate.SkipReason, SkipUnless = nameof(DockerGate.Enabled), SkipType = typeof(DockerGate))]
    public async Task Open_WrongPassword_FailsWithTheServerMessage()
    {
        var error = await Assert.ThrowsAnyAsync<Exception>(async () => await server.OpenAsync("wrong"));

        Assert.Contains("Authentication failed", error.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact(Skip = DockerGate.SkipReason, SkipUnless = nameof(DockerGate.Enabled), SkipType = typeof(DockerGate))]
    public async Task Cancel_SlowStatement_StopsQuickly()
    {
        await using var connection = await server.OpenAsync();

        await CancelScenario.CancelSlowStatementAsync(connection, "SELECT sleep(3), number FROM system.numbers LIMIT 1 SETTINGS function_sleep_max_microseconds_per_block = 100000000");
    }

    [Fact(Skip = DockerGate.SkipReason, SkipUnless = nameof(DockerGate.Enabled), SkipType = typeof(DockerGate))]
    public async Task Cancel_WhileReading_StopsQuickly()
    {
        await using var connection = await server.OpenAsync();

        await CancelScenario.CancelWhileReadingAsync(connection, "SELECT number, toString(number) FROM system.numbers LIMIT 100000000");
    }

    [Fact(Skip = DockerGate.SkipReason, SkipUnless = nameof(DockerGate.Enabled), SkipType = typeof(DockerGate))]
    public async Task Execute_Statement_ReturnsOneResultSet()
    {
        await using var connection = await server.OpenAsync();

        var (sets, _, _) = await MultiResultScenario.ReadAllSetsAsync(connection, "SELECT 1 AS a");

        var set = Assert.Single(sets);
        Assert.Equal(["a"], set.Columns);
        Assert.Single(set.Rows);
    }
}
