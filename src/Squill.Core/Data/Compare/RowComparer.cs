using System.Runtime.CompilerServices;

namespace Squill.Core.Data.Compare;

/// <summary>How a row differs between source and target.</summary>
public enum RowDifferenceKind
{
    /// <summary>The key exists only in the source.</summary>
    OnlyInSource,

    /// <summary>The key exists only in the target.</summary>
    OnlyInTarget,

    /// <summary>The key exists on both sides and some compared columns differ.</summary>
    Changed,
}

/// <summary>One row difference.</summary>
/// <param name="Kind">The kind of difference.</param>
/// <param name="Source">The source row; null when only in the target.</param>
/// <param name="Target">The target row; null when only in the source.</param>
/// <param name="ChangedColumns">Indexes (into the row) of the compared columns that differ; empty unless <paramref name="Kind"/> is <see cref="RowDifferenceKind.Changed"/>.</param>
public sealed record RowDifference(RowDifferenceKind Kind, object?[]? Source, object?[]? Target, IReadOnlyList<int> ChangedColumns);

/// <summary>Counts filled while <see cref="RowComparer.CompareAsync"/> is enumerated; final once the enumeration ends.</summary>
public sealed class RowCompareSummary
{
    /// <summary>Gets the number of rows present and equal on both sides.</summary>
    public long Identical { get; internal set; }

    /// <summary>Gets the number of rows only in the source.</summary>
    public long OnlyInSource { get; internal set; }

    /// <summary>Gets the number of rows only in the target.</summary>
    public long OnlyInTarget { get; internal set; }

    /// <summary>Gets the number of rows present on both sides with different values.</summary>
    public long Changed { get; internal set; }

    /// <summary>Gets a value indicating whether the comparison stopped at the difference limit, so the counts are partial.</summary>
    public bool Truncated { get; internal set; }
}

/// <summary>Streaming merge join of two row sequences ordered by the same key.</summary>
public static class RowComparer
{
    /// <summary>Default maximum number of reported differences.</summary>
    public const int DefaultMaxDifferences = 10_000;

    /// <summary>Compares two key-ordered row sequences and streams the differences.</summary>
    /// <param name="source">Source rows, ordered by the key columns with <see cref="CellValue.Compare"/> semantics (ordinal strings).</param>
    /// <param name="target">Target rows, ordered the same way.</param>
    /// <param name="keyColumns">Indexes of the key columns, in ordering order.</param>
    /// <param name="compareColumns">Indexes of the columns compared for rows with the same key.</param>
    /// <param name="summary">Receives the counts; final when the returned sequence has been fully enumerated.</param>
    /// <param name="maxDifferences">Stop after this many reported differences and set <see cref="RowCompareSummary.Truncated"/>.</param>
    /// <param name="cancellationToken">Cancels the enumeration.</param>
    /// <returns>The differences in key order.</returns>
    /// <exception cref="InvalidOperationException">A side is not strictly ordered by the key (wrong collation or duplicate keys).</exception>
    public static async IAsyncEnumerable<RowDifference> CompareAsync(
        IAsyncEnumerable<object?[]> source,
        IAsyncEnumerable<object?[]> target,
        IReadOnlyList<int> keyColumns,
        IReadOnlyList<int> compareColumns,
        RowCompareSummary summary,
        int maxDifferences = DefaultMaxDifferences,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await using var s = source.GetAsyncEnumerator(cancellationToken);
        await using var t = target.GetAsyncEnumerator(cancellationToken);
        var hasS = await s.MoveNextAsync();
        var hasT = await t.MoveNextAsync();
        object?[]? prevS = null;
        object?[]? prevT = null;
        long reported = 0;

        while (hasS || hasT)
        {
            if (hasS)
            {
                CheckOrder(prevS, s.Current, keyColumns, "source");
            }

            if (hasT)
            {
                CheckOrder(prevT, t.Current, keyColumns, "target");
            }

            var order = !hasT ? -1 : !hasS ? 1 : CompareKeys(s.Current, t.Current, keyColumns);
            RowDifference? diff = null;
            if (order < 0)
            {
                diff = new RowDifference(RowDifferenceKind.OnlyInSource, s.Current, null, []);
            }
            else if (order > 0)
            {
                diff = new RowDifference(RowDifferenceKind.OnlyInTarget, null, t.Current, []);
            }
            else
            {
                var current = s.Current;
                var other = t.Current;
                var changed = compareColumns.Where(c => !CellValue.AreEqual(current[c], other[c])).ToArray();
                if (changed.Length > 0)
                {
                    diff = new RowDifference(RowDifferenceKind.Changed, current, other, changed);
                }
                else
                {
                    summary.Identical++;
                }
            }

            if (diff is not null)
            {
                if (reported >= maxDifferences)
                {
                    summary.Truncated = true;
                    yield break;
                }

                reported++;
                switch (diff.Kind)
                {
                    case RowDifferenceKind.OnlyInSource: summary.OnlyInSource++; break;
                    case RowDifferenceKind.OnlyInTarget: summary.OnlyInTarget++; break;
                    default: summary.Changed++; break;
                }

                yield return diff;
            }

            if (order <= 0)
            {
                prevS = s.Current;
                hasS = await s.MoveNextAsync();
            }

            if (order >= 0)
            {
                prevT = t.Current;
                hasT = await t.MoveNextAsync();
            }
        }
    }

    private static int CompareKeys(object?[] a, object?[] b, IReadOnlyList<int> keys)
    {
        foreach (var k in keys)
        {
            var c = CellValue.Compare(a[k], b[k]);
            if (c != 0)
            {
                return c;
            }
        }

        return 0;
    }

    private static void CheckOrder(object?[]? previous, object?[] current, IReadOnlyList<int> keys, string side)
    {
        if (previous is not null && CompareKeys(previous, current, keys) >= 0)
        {
            throw new InvalidOperationException(
                $"The {side} rows are not strictly ordered by the key: they must be sorted ascending with an ordinal (binary) comparison and the key must be unique.");
        }
    }
}
