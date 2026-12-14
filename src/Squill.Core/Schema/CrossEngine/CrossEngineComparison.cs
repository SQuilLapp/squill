namespace Squill.Core.Schema.CrossEngine;

/// <summary>How an item compares between a SQLite source and a PostgreSQL target.</summary>
public enum CrossEngineVerdict
{
    /// <summary>Identical on both sides.</summary>
    Equal,

    /// <summary>Different text, but the target is what the type mapping produces from the source.</summary>
    EquivalentUnderMapping,

    /// <summary>Not equivalent; see <see cref="CrossEngineItem.Reason"/>.</summary>
    Different,

    /// <summary>Present in the source only.</summary>
    OnlyInSource,

    /// <summary>Present in the target only.</summary>
    OnlyInTarget,
}

/// <summary>The kind of schema object a <see cref="CrossEngineItem"/> describes.</summary>
public enum CrossEngineObject
{
    /// <summary>A table.</summary>
    Table,

    /// <summary>A column.</summary>
    Column,

    /// <summary>The primary key.</summary>
    PrimaryKey,

    /// <summary>A foreign key.</summary>
    ForeignKey,

    /// <summary>An index.</summary>
    Index,
}

/// <summary>One compared object.</summary>
/// <param name="Kind">What kind of object it is.</param>
/// <param name="Table">Source table name (target table name when only in the target).</param>
/// <param name="Subject">Column, key or index description; empty for a table or the primary key.</param>
/// <param name="Verdict">The result.</param>
/// <param name="Mapping">For <see cref="CrossEngineVerdict.EquivalentUnderMapping"/>: the mapping used, for example <c>INTEGER -&gt; bigint</c>.</param>
/// <param name="Reason">For <see cref="CrossEngineVerdict.Different"/>: why.</param>
/// <param name="Warnings">Non-blocking remarks (case difference, defaults that differ, type mapping losses).</param>
public sealed record CrossEngineItem(
    CrossEngineObject Kind,
    string Table,
    string Subject,
    CrossEngineVerdict Verdict,
    string? Mapping = null,
    string? Reason = null,
    IReadOnlyList<string>? Warnings = null);

/// <summary>The result of <see cref="CrossEngineComparer.Compare(SchemaSnapshot, SchemaSnapshot, CrossEngineNames)"/>.</summary>
/// <param name="Items">Items ordered by table, then object kind.</param>
public sealed record CrossEngineComparison(IReadOnlyList<CrossEngineItem> Items)
{
    /// <summary>Number of items with the given verdict.</summary>
    /// <param name="verdict">The verdict to count.</param>
    /// <returns>The count.</returns>
    public int Count(CrossEngineVerdict verdict) => Items.Count(i => i.Verdict == verdict);
}
