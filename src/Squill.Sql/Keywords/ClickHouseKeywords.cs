using System.Collections.Frozen;

namespace Squill.Sql.Keywords;

/// <summary>
/// The ANSI reserved words plus the clause and DDL words of ClickHouse. ClickHouse reserves almost nothing, so the list keeps only words that
/// start or join a clause; every word was checked against <c>system.keywords</c> of ClickHouse 26.11 (docker test <c>ClickHouseDialectServerTests</c>),
/// and the SQL reference at clickhouse.com/docs/sql-reference/statements.
/// </summary>
internal static class ClickHouseKeywords
{
    /// <summary>Gets the case-insensitive set of reserved words.</summary>
    public static FrozenSet<string> Words { get; } = AnsiKeywords.Words.Concat(new[]
    {
        "ALIAS", "ANTI", "ARRAY", "ASOF", "ATTACH", "CLUSTER", "CODEC", "DATABASE", "DATABASES", "DESCRIBE", "DETACH", "DICTIONARY",
        "ENGINE", "EPHEMERAL", "EXPLAIN", "FINAL", "FORMAT", "GLOBAL", "GRANULARITY", "ILIKE", "INTERPOLATE", "MATERIALIZED",
        "OPTIMIZE", "POPULATE", "PREWHERE", "PROJECTION", "QUALIFY", "RENAME", "SAMPLE", "SEMI", "SETTINGS", "SHOW", "SYSTEM",
        "TEMPORARY", "TOTALS", "TRUNCATE", "TTL", "UNDROP", "USE", "WATERMARK",
    }).ToFrozenSet(StringComparer.OrdinalIgnoreCase);
}
