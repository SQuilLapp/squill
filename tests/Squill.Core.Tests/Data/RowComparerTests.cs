using Squill.Core.Data.Compare;
using Xunit;

namespace Squill.Core.Tests.Data;

public sealed class RowComparerTests
{
    private static async IAsyncEnumerable<object?[]> Rows(params object?[][] rows)
    {
        foreach (var r in rows)
        {
            await Task.Yield();
            yield return r;
        }
    }

    private static async Task<(List<RowDifference> Diffs, RowCompareSummary Summary)> Run(object?[][] s, object?[][] t, int[]? key = null, int[]? cols = null, int max = 10_000)
    {
        var summary = new RowCompareSummary();
        var list = new List<RowDifference>();
        await foreach (var d in RowComparer.CompareAsync(Rows(s), Rows(t), key ?? [0], cols ?? [1], summary, max, TestContext.Current.CancellationToken))
        {
            list.Add(d);
        }

        return (list, summary);
    }

    [Fact]
    public async Task Identical_ReportsNothing()
    {
        var (d, s) = await Run([[1, "a"], [2, "b"]], [[1, "a"], [2, "b"]]);
        Assert.Empty(d);
        Assert.Equal(2, s.Identical);
    }

    [Fact]
    public async Task InsertsAndDeletes_AreClassified()
    {
        var (d, s) = await Run([[1, "a"], [3, "c"]], [[2, "b"], [3, "c"]]);
        Assert.Equal([RowDifferenceKind.OnlyInSource, RowDifferenceKind.OnlyInTarget], d.Select(x => x.Kind));
        Assert.Equal(1, s.Identical);
        Assert.Equal(1, s.OnlyInSource);
        Assert.Equal(1, s.OnlyInTarget);
    }

    [Fact]
    public async Task TrailingRows_AreReported()
    {
        var (d, _) = await Run([[1, "a"], [2, "b"]], [[1, "a"], [5, "e"], [6, "f"]]);
        Assert.Equal([RowDifferenceKind.OnlyInSource, RowDifferenceKind.OnlyInTarget, RowDifferenceKind.OnlyInTarget], d.Select(x => x.Kind));
    }

    [Fact]
    public async Task Changed_ListsColumns()
    {
        var (d, s) = await Run([[1, "a", 5]], [[1, "z", 6]], cols: [1, 2]);
        var diff = Assert.Single(d);
        Assert.Equal(RowDifferenceKind.Changed, diff.Kind);
        Assert.Equal([1, 2], diff.ChangedColumns);
        Assert.Equal(1, s.Changed);
    }

    [Fact]
    public async Task CompositeKey_MatchesOnAllColumns()
    {
        var (d, s) = await Run([[1, "a", 1], [1, "b", 2]], [[1, "a", 1], [1, "c", 2]], key: [0, 1], cols: [2]);
        Assert.Equal([RowDifferenceKind.OnlyInSource, RowDifferenceKind.OnlyInTarget], d.Select(x => x.Kind));
        Assert.Equal(1, s.Identical);
    }

    [Fact]
    public async Task Null_EqualsNull_ButNotValue()
    {
        var (d, s) = await Run([[1, null], [2, null], [3, DBNull.Value]], [[1, null], [2, "x"], [3, null]]);
        var diff = Assert.Single(d);
        Assert.Equal(2, diff.Source![0]);
        Assert.Equal(2, s.Identical);
    }

    [Fact]
    public async Task Numbers_CompareByValueAcrossTypes()
    {
        var (d, _) = await Run([[1L, 1m], [2, 2.5]], [[1, 1.00m], [2, 2.5m]]);
        Assert.Empty(d);
    }

    [Fact]
    public void Values_DateTimesBytesStrings()
    {
        Assert.True(CellValue.AreEqual(new DateTime(2020, 1, 1), new DateTime(2020, 1, 1)));
        Assert.False(CellValue.AreEqual(new DateTime(2020, 1, 1), new DateTime(2020, 1, 2)));
        Assert.True(CellValue.AreEqual(new byte[] { 1, 2 }, new byte[] { 1, 2 }));
        Assert.False(CellValue.AreEqual(new byte[] { 1, 2 }, new byte[] { 1, 3 }));
        Assert.False(CellValue.AreEqual("a", "A"));
        Assert.True(CellValue.Compare("B", "a") < 0);
    }

    [Fact]
    public async Task Limit_SetsTruncated()
    {
        var (d, s) = await Run([[1, "a"], [2, "a"], [3, "a"]], [], max: 2);
        Assert.Equal(2, d.Count);
        Assert.True(s.Truncated);
    }

    [Fact]
    public async Task Limit_NotReached_IsNotTruncated()
    {
        var (_, s) = await Run([[1, "a"], [2, "a"]], [], max: 2);
        Assert.False(s.Truncated);
    }

    [Fact]
    public async Task UnsortedInput_Throws()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => Run([[2, "a"], [1, "b"]], [[1, "a"], [2, "b"]]));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Run([[1, "a"], [2, "b"]], [[2, "a"], [1, "b"]]));
    }

    [Fact]
    public async Task CollationOrderedInput_IsDetected()
    {
        // "a" < "B" case-insensitively but "B" < "a" ordinally: the check must refuse instead of mis-merging.
        await Assert.ThrowsAsync<InvalidOperationException>(() => Run([["a", 1], ["B", 2]], [["a", 1], ["B", 2]]));
    }

    [Fact]
    public async Task DuplicateKey_Throws() =>
        await Assert.ThrowsAsync<InvalidOperationException>(() => Run([[1, "a"], [1, "b"]], []));
}
