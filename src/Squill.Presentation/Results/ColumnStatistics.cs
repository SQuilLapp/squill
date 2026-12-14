using System.Globalization;
using Squill.Core;
using Squill.Sql.Ddl;

namespace Squill.Presentation.Results;

/// <summary>One equal-width bucket of a statistics histogram.</summary>
/// <param name="Lower">The inclusive lower bound (ticks for a date column).</param>
/// <param name="Upper">The upper bound, inclusive for the last bucket only (ticks for a date column).</param>
/// <param name="Count">The number of rows in the bucket.</param>
public sealed record HistogramBucket(double Lower, double Upper, int Count);

/// <summary>The statistics of one column over the loaded rows.</summary>
/// <param name="Rows">The number of rows scanned.</param>
/// <param name="Nulls">How many of them are NULL.</param>
/// <param name="Distinct">The number of distinct non-NULL values.</param>
/// <param name="TopValues">The ten most frequent values (NULL included), most frequent first.</param>
/// <param name="Min">The smallest non-NULL value (numbers, dates, text by ordinal comparison), or <see langword="null"/>.</param>
/// <param name="Max">The largest non-NULL value, or <see langword="null"/>.</param>
/// <param name="Mean">The mean of a numeric column, else <see langword="null"/>.</param>
/// <param name="Median">The median of a numeric column, else <see langword="null"/>.</param>
/// <param name="StdDev">The population standard deviation of a numeric column, else <see langword="null"/>.</param>
/// <param name="MinLength">The shortest text length of a text column, else <see langword="null"/>.</param>
/// <param name="AvgLength">The mean text length of a text column, else <see langword="null"/>.</param>
/// <param name="MaxLength">The longest text length of a text column, else <see langword="null"/>.</param>
/// <param name="Histogram">20 equal-width buckets for a numeric or date column, else empty.</param>
public sealed record ColumnStatistics(
    long Rows,
    long Nulls,
    int Distinct,
    IReadOnlyList<ValueCount> TopValues,
    object? Min,
    object? Max,
    double? Mean,
    double? Median,
    double? StdDev,
    int? MinLength,
    double? AvgLength,
    int? MaxLength,
    IReadOnlyList<HistogramBucket> Histogram)
{
    /// <summary>The number of histogram buckets.</summary>
    public const int BucketCount = 20;

    private const int TopCount = 10;
    private const int CancellationCheckInterval = 4096;

    /// <summary>Gets the share of NULL rows, from 0 to 100.</summary>
    public double NullPercent => Rows == 0 ? 0 : 100.0 * Nulls / Rows;

    /// <summary>Computes the statistics of a column over the rows loaded so far, on the calling thread.</summary>
    /// <param name="source">The grid data (pass the filtered view to describe only the visible rows).</param>
    /// <param name="column">Zero-based column index.</param>
    /// <param name="ct">Checked every 4,096 distinct values.</param>
    /// <returns>The statistics; numbers and dates get min, max and a histogram, numbers also mean, median and deviation, text its length range.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was cancelled during the scan.</exception>
    public static ColumnStatistics Compute(IGridDataSource source, int column, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(source);
        var (counts, _) = ColumnValueCounts.Compute(source, column, int.MaxValue, ct);
        var nulls = counts.FirstOrDefault(c => c.Value is null)?.Count ?? 0;
        var distinct = counts.Count - (nulls > 0 ? 1 : 0);
        var top = counts.Take(TopCount).ToList();

        var type = source.Columns[column].ClrType;
        type = Nullable.GetUnderlyingType(type) ?? type;
        var numeric = IsNumeric(type);
        var temporal = type == typeof(DateTime) || type == typeof(DateOnly) || type == typeof(DateTimeOffset);
        var text = type == typeof(string);

        // The value list is already distinct: scan it once, weighted by count.
        object? min = null, max = null;
        var numbers = new List<double>();
        int? minLen = null, maxLen = null;
        long lengthSum = 0;
        var i = 0;
        foreach (var (value, count) in counts)
        {
            if (i++ % CancellationCheckInterval == 0)
                ct.ThrowIfCancellationRequested();
            if (value is null)
                continue;
            if (numeric || temporal)
            {
                var d = ToDouble(value);
                for (var k = 0; k < count; k++)
                    numbers.Add(d);
                if (min is null || d < ToDouble(min))
                    min = value;
                if (max is null || d > ToDouble(max))
                    max = value;
            }
            else if (text && value is string s)
            {
                if (min is null || string.CompareOrdinal(s, (string)min) < 0)
                    min = s;
                if (max is null || string.CompareOrdinal(s, (string)max) > 0)
                    max = s;
                minLen = Math.Min(minLen ?? s.Length, s.Length);
                maxLen = Math.Max(maxLen ?? s.Length, s.Length);
                lengthSum += (long)s.Length * count;
            }
        }

        var nonNull = source.RowCount - nulls;
        double? mean = null, median = null, stdDev = null;
        IReadOnlyList<HistogramBucket> histogram = [];
        if (numbers.Count > 0)
        {
            var array = numbers.ToArray();
            histogram = BuildHistogram(array, ToDouble(min!), ToDouble(max!));
            if (numeric)
            {
                var m = array.Average();
                mean = m;
                stdDev = Math.Sqrt(array.Sum(v => (v - m) * (v - m)) / array.Length);
                median = MedianOf(array);
            }
        }

        return new ColumnStatistics(source.RowCount, nulls, distinct, top, min, max, mean, median, stdDev,
            minLen, text && nonNull > 0 ? (double)lengthSum / nonNull : null, maxLen, histogram);
    }

    /// <summary>Builds the read-only aggregate query that describes a column on the server.</summary>
    /// <param name="schema">The schema of the source table, or <see langword="null"/>.</param>
    /// <param name="table">The source table.</param>
    /// <param name="column">The column name.</param>
    /// <param name="dialect">The dialect used to quote the names.</param>
    /// <param name="numeric">Whether the column is numeric (adds <c>AVG</c>).</param>
    /// <returns>One SELECT returning <c>row_count</c>, <c>non_null_count</c>, <c>distinct_count</c>, <c>min_value</c>, <c>max_value</c> and, for numbers, <c>avg_value</c>.</returns>
    public static string ServerQuery(string? schema, string table, string column, DatabaseDialect dialect, bool numeric)
    {
        var c = SqlQuoting.Quote(column, dialect);
        var avg = numeric ? $", AVG({c}) AS avg_value" : "";
        var from = SqlQuoting.QualifiedName(schema, table, dialect);
        return $"SELECT COUNT(*) AS row_count, COUNT({c}) AS non_null_count, COUNT(DISTINCT {c}) AS distinct_count, "
            + $"MIN({c}) AS min_value, MAX({c}) AS max_value{avg} FROM {from}";
    }

    /// <summary>Tells whether a CLR type is a number (integers, floating point, decimal).</summary>
    /// <param name="type">The column type, nullable or not.</param>
    /// <returns><see langword="true"/> for a numeric type.</returns>
    public static bool IsNumeric(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        type = Nullable.GetUnderlyingType(type) ?? type;
        return Type.GetTypeCode(type) is >= TypeCode.SByte and <= TypeCode.Decimal && type != typeof(char);
    }

    private static double ToDouble(object value) => value switch
    {
        DateTime d => d.Ticks,
        DateOnly d => d.ToDateTime(TimeOnly.MinValue).Ticks,
        DateTimeOffset d => d.DateTime.Ticks,
        IConvertible c => c.ToDouble(CultureInfo.InvariantCulture),
        _ => double.NaN,
    };

    private static List<HistogramBucket> BuildHistogram(double[] values, double min, double max)
    {
        var width = (max - min) / BucketCount;
        var buckets = new int[BucketCount];
        foreach (var v in values)
            buckets[width == 0 ? 0 : Math.Min(BucketCount - 1, (int)((v - min) / width))]++;
        return [.. buckets.Select((count, b) => new HistogramBucket(min + (b * width), min + ((b + 1) * width), count))];
    }

    // Quickselect (no full sort): the k-th order statistic, then the largest of the lower part for an even count.
    private static double MedianOf(double[] a)
    {
        var k = a.Length / 2;
        var upper = Select(a, k);
        if (a.Length % 2 == 1)
            return upper;
        var lower = double.MinValue;
        for (var i = 0; i < k; i++)
            lower = Math.Max(lower, a[i]);
        return (lower + upper) / 2;
    }

    private static double Select(double[] a, int k)
    {
        int lo = 0, hi = a.Length - 1;
        while (lo < hi)
        {
            var pivot = a[lo + ((hi - lo) / 2)];
            int i = lo, j = hi;
            while (i <= j)
            {
                while (a[i] < pivot)
                    i++;
                while (a[j] > pivot)
                    j--;
                if (i <= j)
                {
                    (a[i], a[j]) = (a[j], a[i]);
                    i++;
                    j--;
                }
            }

            if (k <= j)
                hi = j;
            else if (k >= i)
                lo = i;
            else
                return a[k];
        }

        return a[k];
    }
}
