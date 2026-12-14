using Squill.Core;
using Squill.Presentation.Results;
using Xunit;

namespace Squill.Presentation.Tests.Results;

public sealed class ColumnStatisticsTests
{
    private sealed class ListSource(Type type, IReadOnlyList<object?> values) : IGridDataSource
    {
        public IReadOnlyList<ColumnInfo> Columns { get; } = [new("c", "x", type, true, 0)];

        public long RowCount => values.Count;

        public bool IsComplete => true;

        public bool IsTruncated => false;

        public event EventHandler? Changed
        {
            add { }
            remove { }
        }

        public object? GetCell(long row, int column) => values[(int)row];
    }

    private static ColumnStatistics Stats(Type type, params object?[] values) =>
        ColumnStatistics.Compute(new ListSource(type, values), 0, CancellationToken.None);

    [Fact]
    public void Numbers_AllStatistics()
    {
        var s = Stats(typeof(int), 1, 2, 2, 3, 10, null);
        Assert.Equal(6, s.Rows);
        Assert.Equal(1, s.Nulls);
        Assert.Equal(4, s.Distinct);
        Assert.Equal(1, s.Min);
        Assert.Equal(10, s.Max);
        Assert.Equal(3.6, s.Mean!.Value, 6);
        Assert.Equal(2, s.Median);
        Assert.Equal(Math.Sqrt(((2.6 * 2.6) + (1.6 * 1.6 * 2) + (0.6 * 0.6) + (6.4 * 6.4)) / 5), s.StdDev!.Value, 6);
        Assert.Equal(100.0 / 6, s.NullPercent, 6);
        Assert.Null(s.MinLength);
    }

    [Fact]
    public void Median_EvenCount_IsMeanOfMiddlePair()
    {
        Assert.Equal(2.5, Stats(typeof(double), 4.0, 1.0, 3.0, 2.0).Median);
    }

    [Fact]
    public void Text_LengthRangeAndOrdinalMinMax_NoNumbers()
    {
        var s = Stats(typeof(string), "bb", "a", "Cccc", null);
        Assert.Equal("Cccc", s.Min);
        Assert.Equal("bb", s.Max);
        Assert.Equal(1, s.MinLength);
        Assert.Equal(4, s.MaxLength);
        Assert.Equal(7.0 / 3, s.AvgLength!.Value, 6);
        Assert.Null(s.Mean);
        Assert.Empty(s.Histogram);
    }

    [Fact]
    public void Histogram_HasTwentyBucketsCoveringEveryRow()
    {
        var s = Stats(typeof(int), Enumerable.Range(0, 100).Cast<object?>().ToArray());
        Assert.Equal(20, s.Histogram.Count);
        Assert.All(s.Histogram, b => Assert.Equal(5, b.Count));
        Assert.Equal(0, s.Histogram[0].Lower);
        Assert.Equal(99, s.Histogram[^1].Upper, 6);
    }

    [Fact]
    public void ConstantColumn_PutsEveryRowInTheFirstBucket()
    {
        var s = Stats(typeof(int), 5, 5, 5);
        Assert.Equal(3, s.Histogram[0].Count);
        Assert.Equal(3, s.Histogram.Sum(b => b.Count));
    }

    [Fact]
    public void Dates_MinMaxAndHistogram_NoMean()
    {
        var a = new DateTime(2020, 1, 1);
        var b = new DateTime(2021, 1, 1);
        var s = Stats(typeof(DateTime), b, a, a);
        Assert.Equal(a, s.Min);
        Assert.Equal(b, s.Max);
        Assert.Null(s.Mean);
        Assert.Equal(3, s.Histogram.Sum(x => x.Count));
        Assert.Equal(2, s.Histogram[0].Count);
    }

    [Fact]
    public void TopValues_CappedAtTen_AndAllNullColumn()
    {
        Assert.Equal(10, Stats(typeof(int), Enumerable.Range(0, 30).Cast<object?>().ToArray()).TopValues.Count);
        var s = Stats(typeof(int), null, null);
        Assert.Equal(2, s.Nulls);
        Assert.Equal(0, s.Distinct);
        Assert.Null(s.Min);
        Assert.Null(s.Median);
    }

    [Fact]
    public void FilteredSource_DescribesOnlyItsRows()
    {
        var s = ColumnStatistics.Compute(new ListSource(typeof(int), [7, 8]), 0, CancellationToken.None);
        Assert.Equal(2, s.Rows);
    }

    [Theory]
    [InlineData(DatabaseDialect.PostgreSql, "\"public\".\"t\"", "\"c\"")]
    [InlineData(DatabaseDialect.MySql, "`public`.`t`", "`c`")]
    [InlineData(DatabaseDialect.SqlServer, "[public].[t]", "[c]")]
    public void ServerQuery_QuotesPerDialect(DatabaseDialect dialect, string table, string col)
    {
        var sql = ColumnStatistics.ServerQuery("public", "t", "c", dialect, numeric: true);
        Assert.Equal($"SELECT COUNT(*) AS row_count, COUNT({col}) AS non_null_count, COUNT(DISTINCT {col}) AS distinct_count, MIN({col}) AS min_value, MAX({col}) AS max_value, AVG({col}) AS avg_value FROM {table}", sql);
        Assert.DoesNotContain("AVG", ColumnStatistics.ServerQuery(null, "t", "c", dialect, numeric: false), StringComparison.Ordinal);
    }
}
