namespace Squill.Presentation.Results.Charts;

/// <summary>The drawing style of a chart.</summary>
public enum ChartKind
{
    /// <summary>One bar per category and series.</summary>
    Bar,

    /// <summary>A polyline per series.</summary>
    Line,

    /// <summary>A polyline per series with the area down to zero filled.</summary>
    Area,

    /// <summary>One dot per point.</summary>
    Scatter,

    /// <summary>Slices of the first series.</summary>
    Pie,
}

/// <summary>How rows sharing the same X value are combined.</summary>
public enum ChartAggregation
{
    /// <summary>Every row is a point.</summary>
    None,

    /// <summary>The sum of the values.</summary>
    Sum,

    /// <summary>The number of non-null values.</summary>
    Count,

    /// <summary>The mean of the values.</summary>
    Avg,

    /// <summary>The smallest value.</summary>
    Min,

    /// <summary>The largest value.</summary>
    Max,
}

/// <summary>What the X axis holds.</summary>
public enum ChartXKind
{
    /// <summary>Labels laid on equal slots; the X of a point is its slot index.</summary>
    Category,

    /// <summary>Numbers on a linear scale.</summary>
    Number,

    /// <summary>Dates on a linear scale; the X of a point is a number of days since 0001-01-01.</summary>
    Time,
}

/// <summary>What to draw from a result.</summary>
/// <param name="Kind">The chart style.</param>
/// <param name="XColumn">Zero-based index of the X column.</param>
/// <param name="YColumns">Zero-based indexes of the numeric columns, one series each.</param>
/// <param name="Aggregation">How repeated X values are combined; <see cref="ChartAggregation.None"/> keeps every row.</param>
/// <param name="SortByX">Whether points are ordered by X (labels ordinally, numbers and dates by value).</param>
public sealed record ChartSettings(ChartKind Kind, int XColumn, IReadOnlyList<int> YColumns, ChartAggregation Aggregation, bool SortByX);

/// <summary>One point of a series.</summary>
/// <param name="X">The position on the X axis (see <see cref="ChartXKind"/>).</param>
/// <param name="Y">The value.</param>
/// <param name="Label">The X value as text.</param>
public sealed record ChartPoint(double X, double Y, string Label);

/// <summary>The points of one numeric column.</summary>
/// <param name="Name">The column name.</param>
/// <param name="Points">The points in X order of the chart.</param>
public sealed record ChartSeries(string Name, IReadOnlyList<ChartPoint> Points);

/// <summary>A tick of an axis.</summary>
/// <param name="Value">The position on the axis.</param>
/// <param name="Label">The text shown.</param>
public sealed record AxisTick(double Value, string Label);

/// <summary>Everything a head needs to draw a chart.</summary>
/// <param name="Kind">The chart style.</param>
/// <param name="XKind">What the X axis holds; always <see cref="ChartXKind.Category"/> for bars and pies.</param>
/// <param name="Series">The series; empty when there is nothing to draw.</param>
/// <param name="XLabels">The category labels (slot index = X), empty for number and time axes.</param>
/// <param name="XMin">The left end of the X axis.</param>
/// <param name="XMax">The right end of the X axis.</param>
/// <param name="YMin">The bottom end of the Y axis (a tick).</param>
/// <param name="YMax">The top end of the Y axis (a tick).</param>
/// <param name="XTicks">The X ticks; empty for categories.</param>
/// <param name="YTicks">The Y ticks.</param>
/// <param name="Notice">A sentence saying the data was reduced, or <see langword="null"/>.</param>
public sealed record ChartData(
    ChartKind Kind,
    ChartXKind XKind,
    IReadOnlyList<ChartSeries> Series,
    IReadOnlyList<string> XLabels,
    double XMin,
    double XMax,
    double YMin,
    double YMax,
    IReadOnlyList<AxisTick> XTicks,
    IReadOnlyList<AxisTick> YTicks,
    string? Notice)
{
    /// <summary>Gets whether there is nothing to draw.</summary>
    public bool IsEmpty => Series.Count == 0 || Series.All(s => s.Points.Count == 0);

    /// <summary>Gets the chart with no data.</summary>
    /// <param name="kind">The chart style.</param>
    /// <returns>A chart with no series.</returns>
    public static ChartData Empty(ChartKind kind) => new(kind, ChartXKind.Category, [], [], 0, 1, 0, 1, [], [], null);
}
