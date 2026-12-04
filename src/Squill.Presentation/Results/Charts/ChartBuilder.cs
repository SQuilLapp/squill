using System.Globalization;
using Squill.Core;
using Squill.Presentation.Localization;

namespace Squill.Presentation.Results.Charts;

/// <summary>Turns the loaded rows of a result into <see cref="ChartData"/>.</summary>
public static class ChartBuilder
{
    /// <summary>The most points kept per series.</summary>
    public const int MaxPoints = 10_000;

    /// <summary>The most slices of a pie before the rest is gathered in "Other".</summary>
    public const int MaxSlices = 12;

    private const int CancellationCheckInterval = 4096;

    private sealed record Row(string Label, double X, double?[] Y);

    private sealed class Acc
    {
        internal double Sum;
        internal int Count;
        internal double Min = double.MaxValue;
        internal double Max = double.MinValue;

        internal void Add(double v)
        {
            Sum += v;
            Count++;
            Min = Math.Min(Min, v);
            Max = Math.Max(Max, v);
        }
    }

    /// <summary>Guesses the settings: the first text or date column is X (else the first column), numeric columns are the series.</summary>
    /// <param name="columns">The result columns.</param>
    /// <returns>Bar for a text X, Line for a date or number X; no aggregation, sorted by X for dates and numbers.</returns>
    public static ChartSettings GuessSettings(IReadOnlyList<ColumnInfo> columns)
    {
        ArgumentNullException.ThrowIfNull(columns);
        var x = -1;
        for (var i = 0; i < columns.Count && x < 0; i++)
        {
            if (!IsNumeric(columns[i].ClrType))
                x = i;
        }

        if (x < 0)
            x = 0;
        var y = Enumerable.Range(0, columns.Count).Where(i => i != x && IsNumeric(columns[i].ClrType)).ToArray();
        var kind = columns.Count > 0 && XKindOf(columns[x].ClrType) == ChartXKind.Category ? ChartKind.Bar : ChartKind.Line;
        return new ChartSettings(kind, x, y, ChartAggregation.None, kind == ChartKind.Line);
    }

    /// <summary>Builds the chart over the rows loaded so far on the calling thread.</summary>
    /// <param name="source">The grid data.</param>
    /// <param name="settings">What to draw.</param>
    /// <param name="ct">Checked every 4,096 rows.</param>
    /// <param name="maxPoints">The most points kept per series; more are thinned by a stride.</param>
    /// <returns>The chart; <see cref="ChartData.IsEmpty"/> when there are no rows, no series, or a column index is out of range.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was cancelled during the scan.</exception>
    public static ChartData Build(IGridDataSource source, ChartSettings settings, CancellationToken ct, int maxPoints = MaxPoints)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(settings);
        var columns = source.Columns;
        var kind = settings.Kind;
        if (settings.XColumn < 0 || settings.XColumn >= columns.Count || settings.YColumns.Count == 0
            || settings.YColumns.Any(c => c < 0 || c >= columns.Count))
            return ChartData.Empty(kind);

        var category = kind is ChartKind.Bar or ChartKind.Pie || XKindOf(columns[settings.XColumn].ClrType) == ChartXKind.Category;
        var xKind = category ? ChartXKind.Category : XKindOf(columns[settings.XColumn].ClrType);
        var yColumns = kind == ChartKind.Pie ? settings.YColumns.Take(1).ToArray() : [.. settings.YColumns];
        var rows = Read(source, settings.XColumn, yColumns, category, ct);
        var aggregation = settings.Aggregation == ChartAggregation.None && kind == ChartKind.Pie ? ChartAggregation.Sum : settings.Aggregation;
        if (aggregation != ChartAggregation.None)
            rows = Aggregate(rows, aggregation, yColumns.Length, category);
        if (kind == ChartKind.Pie)
            return BuildPie(rows, columns[yColumns[0]].Name);

        if (settings.SortByX)
            rows = category ? [.. rows.OrderBy(r => r.Label, StringComparer.Ordinal)] : [.. rows.OrderBy(r => r.X)];
        string? notice = null;
        if (rows.Count > maxPoints)
        {
            var stride = (int)Math.Ceiling(rows.Count / (double)maxPoints);
            notice = UiText.Format("chart.sampled", (rows.Count + stride - 1) / stride, rows.Count);
            rows = [.. rows.Where((_, i) => i % stride == 0)];
        }

        var xs = category ? Enumerable.Range(0, rows.Count).Select(i => (double)i).ToArray() : [.. rows.Select(r => r.X)];
        var series = new List<ChartSeries>();
        for (var s = 0; s < yColumns.Length; s++)
        {
            var points = new List<ChartPoint>();
            for (var i = 0; i < rows.Count; i++)
            {
                if (rows[i].Y[s] is { } y)
                    points.Add(new ChartPoint(xs[i], y, rows[i].Label));
            }

            series.Add(new ChartSeries(columns[yColumns[s]].Name, points));
        }

        var all = series.SelectMany(s => s.Points).ToList();
        if (all.Count == 0)
            return ChartData.Empty(kind);
        var yMin = all.Min(p => p.Y);
        var yMax = all.Max(p => p.Y);
        if (kind is ChartKind.Bar or ChartKind.Area)
        {
            yMin = Math.Min(yMin, 0);
            yMax = Math.Max(yMax, 0);
        }

        var yTicks = AxisTicks.Numbers(yMin, yMax);
        double xMin, xMax;
        IReadOnlyList<AxisTick> xTicks = [];
        if (category)
        {
            (xMin, xMax) = (-0.5, rows.Count - 0.5);
        }
        else
        {
            xMin = xs.Min();
            xMax = xs.Max();
            if (xKind == ChartXKind.Number)
            {
                xTicks = AxisTicks.Numbers(xMin, xMax);
                (xMin, xMax) = (xTicks[0].Value, xTicks[^1].Value);
            }
            else
            {
                if (Math.Abs(xMax - xMin) <= double.Epsilon) // exact equality, spelled without ==
                    (xMin, xMax) = (xMin - 1, xMax + 1);
                xTicks = AxisTicks.Dates(xMin, xMax);
            }
        }

        return new ChartData(
            kind,
            xKind,
            series,
            category ? [.. rows.Select(r => r.Label)] : [],
            xMin,
            xMax,
            yTicks[0].Value,
            yTicks[^1].Value,
            xTicks,
            yTicks,
            notice);
    }

    private static List<Row> Read(IGridDataSource source, int xColumn, int[] yColumns, bool category, CancellationToken ct)
    {
        var columns = source.Columns;
        var xInfo = columns[xColumn];
        var rows = new List<Row>();
        for (long r = 0; r < source.RowCount; r++)
        {
            if (r % CancellationCheckInterval == 0)
                ct.ThrowIfCancellationRequested();
            var xCell = source.GetCell(r, xColumn);
            var x = double.NaN;
            if (!category)
            {
                if (ToX(xCell) is not { } v)
                    continue;
                x = v;
            }

            var label = xCell is null ? UiText.Get("chart.null") : CellFormatter.Format(xCell, xInfo) ?? string.Empty;
            var ys = new double?[yColumns.Length];
            for (var s = 0; s < ys.Length; s++)
                ys[s] = ToDouble(source.GetCell(r, yColumns[s]));
            rows.Add(new Row(label, x, ys));
        }

        return rows;
    }

    private static List<Row> Aggregate(List<Row> rows, ChartAggregation aggregation, int seriesCount, bool category)
    {
        var groups = new Dictionary<string, (Row First, Acc[] Accs)>(StringComparer.Ordinal);
        foreach (var row in rows)
        {
            var key = category ? row.Label : row.X.ToString("R", CultureInfo.InvariantCulture);
            if (!groups.TryGetValue(key, out var group))
                groups[key] = group = (row, Enumerable.Range(0, seriesCount).Select(_ => new Acc()).ToArray());
            for (var s = 0; s < seriesCount; s++)
            {
                if (row.Y[s] is { } v)
                    group.Accs[s].Add(v);
            }
        }

        return [.. groups.Values.Select(g => g.First with { Y = [.. g.Accs.Select(a => Combine(a, aggregation))] })];
    }

    private static double? Combine(Acc a, ChartAggregation aggregation) => aggregation switch
    {
        ChartAggregation.Count => a.Count,
        _ when a.Count == 0 => null,
        ChartAggregation.Sum => a.Sum,
        ChartAggregation.Avg => a.Sum / a.Count,
        ChartAggregation.Min => a.Min,
        _ => a.Max,
    };

    private static ChartData BuildPie(List<Row> rows, string name)
    {
        var slices = rows.Where(r => r.Y[0] is > 0).OrderByDescending(r => r.Y[0]).Select(r => (r.Label, Value: r.Y[0]!.Value)).ToList();
        if (slices.Count > MaxSlices)
        {
            var other = slices.Skip(MaxSlices).Sum(s => s.Value);
            slices = [.. slices.Take(MaxSlices), (UiText.Get("chart.restSlice"), other)];
        }

        if (slices.Count == 0)
            return ChartData.Empty(ChartKind.Pie);
        var points = slices.Select((s, i) => new ChartPoint(i, s.Value, s.Label)).ToList();
        return new ChartData(ChartKind.Pie, ChartXKind.Category, [new ChartSeries(name, points)], [.. slices.Select(s => s.Label)], -0.5, slices.Count - 0.5, 0, 1, [], [], null);
    }

    private static bool IsNumeric(Type t) =>
        (Nullable.GetUnderlyingType(t) ?? t) is var u && Type.GetTypeCode(u) is >= TypeCode.SByte and <= TypeCode.Decimal && u != typeof(char);

    private static ChartXKind XKindOf(Type t)
    {
        var u = Nullable.GetUnderlyingType(t) ?? t;
        if (u == typeof(DateTime) || u == typeof(DateOnly) || u == typeof(DateTimeOffset))
            return ChartXKind.Time;
        return IsNumeric(u) ? ChartXKind.Number : ChartXKind.Category;
    }

    private static double? ToX(object? value) => value switch
    {
        DateTime d => (double)d.Ticks / TimeSpan.TicksPerDay,
        DateOnly d => d.DayNumber,
        DateTimeOffset d => (double)d.DateTime.Ticks / TimeSpan.TicksPerDay,
        _ => ToDouble(value),
    };

    private static double? ToDouble(object? value)
    {
        if (value is null || value is bool || value is char || Type.GetTypeCode(value.GetType()) is < TypeCode.SByte or > TypeCode.Decimal)
            return null;
        var d = Convert.ToDouble(value, CultureInfo.InvariantCulture);
        return double.IsFinite(d) ? d : null;
    }
}
