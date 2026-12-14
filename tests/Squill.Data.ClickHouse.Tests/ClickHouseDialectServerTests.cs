using Squill.Corpus;
using Squill.Core;
using Squill.Data.RoundTrip;
using Squill.Sql.Ddl;
using Squill.Sql.Functions;
using Squill.Sql.Lexing;
using Xunit;

namespace Squill.Data.ClickHouse.Tests;

/// <summary>The SQL dialect of the editor checked against a real ClickHouse server: corpus, keyword, type and function lists.</summary>
public sealed class ClickHouseDialectServerTests(ClickHouseFixture server) : IClassFixture<ClickHouseFixture>
{
    private static readonly string[] SampleSchema =
    [
        "create table if not exists customers (id UInt32, name String, email String, created_at DateTime) engine = ReplacingMergeTree order by id",
        "create table if not exists orders (id UInt32, customer_id UInt32, placed_on Date, total Decimal(10, 2)) engine = MergeTree order by id",
    ];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // The corpus statements marked unsupported are skipped by the parser test only: the server still has to accept them.
    [Fact(Skip = DockerGate.SkipReason, SkipUnless = nameof(DockerGate.Enabled), SkipType = typeof(DockerGate))]
    public async Task EveryValidStatement_IsAcceptedByTheServer()
    {
        await using var connection = await server.OpenAsync();
        foreach (var statement in SampleSchema)
        {
            await MultiResultScenario.RunAsync(connection, statement);
        }

        var failures = await SqlCorpusScenario.RunAsync(connection, DatabaseDialect.ClickHouse, "clickhouse", null, null);

        Assert.True(failures.Count == 0, string.Join("\n", failures));
    }

    [Fact(Skip = DockerGate.SkipReason, SkipUnless = nameof(DockerGate.Enabled), SkipType = typeof(DockerGate))]
    public async Task EveryInvalidStatement_IsRejectedByTheServer()
    {
        await using var connection = await server.OpenAsync();
        var accepted = new List<string>();
        foreach (var entry in SqlCorpus.Load("clickhouse", "invalid"))
        {
            try
            {
                await MultiResultScenario.RunAsync(connection, entry.Sql);
                accepted.Add(entry.Sql);
            }
            catch (Exception)
            {
                // rejected, as expected
            }
        }

        Assert.True(accepted.Count == 0, "accepted: " + string.Join(" | ", accepted));
    }

    [Fact(Skip = DockerGate.SkipReason, SkipUnless = nameof(DockerGate.Enabled), SkipType = typeof(DockerGate))]
    public async Task KeywordTypeAndFunctionLists_AreKnownToTheServer()
    {
        await using var connection = await server.OpenAsync();
        var keywords = await ColumnAsync(connection, "select keyword from system.keywords");
        var keywordWords = keywords.SelectMany(k => k.Split(' ')).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var types = await ColumnAsync(connection, "select name from system.data_type_families");
        var functions = await ColumnAsync(connection, "select name from system.functions");
        var functionSet = functions.ToHashSet(StringComparer.OrdinalIgnoreCase);

        // every ClickHouse-specific word of the keyword list is a word of the server's own parser (the ANSI part is not checked)
        var tokenizer = SqlTokenizers.For(DatabaseDialect.ClickHouse);
        var unknownKeywords = ClickHouseOnlyWords().Where(w => !keywordWords.Contains(w)).ToList();
        Assert.True(unknownKeywords.Count == 0, "keywords unknown to the server: " + string.Join(", ", unknownKeywords));
        Assert.All(ClickHouseOnlyWords(), w => Assert.Equal(TokenKind.Keyword, tokenizer.Tokenize(w)[0].Kind));

        var typeNames = types.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var unknownTypes = DataTypeCatalog.For(DatabaseDialect.ClickHouse).Select(t => t.Split('(')[0]).Where(t => !typeNames.Contains(t)).ToList();
        Assert.True(unknownTypes.Count == 0, "types unknown to the server: " + string.Join(", ", unknownTypes));

        // TRIM is parsed as syntax, not defined as a function
        var unknownFunctions = FunctionCatalog.For(DatabaseDialect.ClickHouse).Select(f => f.Name).Where(n => !functionSet.Contains(n) && !keywordWords.Contains(n)).ToList();
        Assert.True(unknownFunctions.Count == 0, "functions unknown to the server: " + string.Join(", ", unknownFunctions));
    }

    // Words the tokenizer reads as keywords but ANSI does not list: probe a candidate list wide enough to see every addition.
    private static IEnumerable<string> ClickHouseOnlyWords() =>
    [
        "ALIAS", "ANTI", "ARRAY", "ASOF", "ATTACH", "CLUSTER", "CODEC", "DATABASE", "DATABASES", "DESCRIBE", "DETACH", "DICTIONARY",
        "ENGINE", "EPHEMERAL", "EXPLAIN", "FINAL", "FORMAT", "GLOBAL", "GRANULARITY", "ILIKE", "INTERPOLATE", "MATERIALIZED",
        "OPTIMIZE", "POPULATE", "PREWHERE", "PROJECTION", "QUALIFY", "RENAME", "SAMPLE", "SEMI", "SETTINGS", "SHOW", "SYSTEM",
        "TEMPORARY", "TOTALS", "TRUNCATE", "TTL", "UNDROP", "USE", "WATERMARK",
    ];

    private static async Task<List<string>> ColumnAsync(ClickHouseDatabaseConnection connection, string sql)
    {
        await using var result = await connection.ExecuteAsync(sql, [], Token);
        var rows = await result.ReadAllAsync(100_000, Token);
        return [.. rows.Select(r => Convert.ToString(r[0], System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty)];
    }
}
