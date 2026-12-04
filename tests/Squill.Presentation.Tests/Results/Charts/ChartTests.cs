using Squill.Core;
using Squill.Presentation.Results;
using Squill.Presentation.Results.Charts;
using Xunit;

namespace Squill.Presentation.Tests.Results.Charts;

public sealed class ChartTests
{
    private sealed class TableSource(IReadOnlyList<ColumnInfo> columns, IReadOnlyList<object?[]> rows) : IGridDataSource
    {
        public IReadOnlyList<ColumnInfo> Columns => columns;

        public long RowCount => rows.Count;

        public bool IsComplete => true;

        public bool IsTruncated => false;

        public event EventHandler? Changed
        {
            add { }
            remove { }
        }

        public object? GetCell(long row, int column) => rows[(int)row][column];
    }

    private static ColumnInfo Col(string name, Type type) => new(name, type.Name, type, true, 0);

    private static ChartData Build(ChartSettings s, IReadOnlyList<ColumnInfo> cols, params object?[][] rows) =>
        ChartBuilder.Build(new TableSource(cols, rows), s, CancellationToken.None);

    [Fact]
    public void Guess_TextXIsBar_DateAndNumberXAreLine()
    {
        var text = ChartBuilder.GuessSettings([Col("city", typeof(string)), Col("n", typeof(int)), Col("m", typeof(double)), Col("t", typeof(string))]);
        Assert.Equal((ChartKind.Bar, 0), (text.Kind, text.XColumn));
        Assert.Equal([1, 2], text.YColumns);

        var date = ChartBuilder.GuessSettings([Col("n", typeof(int)), Col("d", typeof(DateTime)), Col("m", typeof(decimal))]);
        Assert.Equal((ChartKind.Line, 1), (date.Kind, date.XColumn));
        Assert.Equal([0, 2], date.YColumns);

        var numbers = ChartBuilder.GuessSettings([Col("a", typeof(int)), Col("b", typeof(int))]);
        Assert.Equal((ChartKind.Line, 0), (numbers.Kind, numbers.XColumn));
        Assert.Equal([1], numbers.YColumns);
    }

    [Theory]
    [InlineData(ChartAggregation.Sum, 6)]
    [InlineData(ChartAggregation.Count, 2)]
    [InlineData(ChartAggregation.Avg, 3)]
    [InlineData(ChartAggregation.Min, 2)]
    [InlineData(ChartAggregation.Max, 4)]
    public void Aggregation_CombinesRepeatedX(ChartAggregation aggregation, double expected)
    {
        var data = Build(new ChartSettings(ChartKind.Bar, 0, [1], aggregation, false), [Col("k", typeof(string)), Col("v", typeof(int))],
            ["a", 2], ["b", 9], ["a", 4], ["a", null]);
        Assert.Equal(["a", "b"], data.XLabels);
        Assert.Equal(expected, data.Series[0].Points[0].Y);
    }

    [Fact]
    public void NoAggregation_KeepsEveryRow_SkipsNullY_AndSorts()
    {
        var data = Build(new ChartSettings(ChartKind.Line, 0, [1], ChartAggregation.None, true), [Col("x", typeof(int)), Col("y", typeof(double))],
            [3, 1.0], [1, null], [2, 5.0]);
        Assert.Equal(ChartXKind.Number, data.XKind);
        Assert.Equal([(2d, 5d), (3d, 1d)], data.Series[0].Points.Select(p => (p.X, p.Y)).ToArray());
    }

    [Fact]
    public void NumberTicks_AreRound_AndCoverTheRange()
    {
        var ticks = AxisTicks.Numbers(0, 97);
        Assert.Equal(["0", "20", "40", "60", "80", "100"], ticks.Select(t => t.Label));
        Assert.Equal(["4", "4.5", "5", "5.5", "6"], AxisTicks.Numbers(5, 5).Select(t => t.Label));
        Assert.Equal(["0", "0.5", "1"], AxisTicks.Numbers(0.1, 0.9, 3).Select(t => t.Label));
    }

    [Fact]
    public void DateTicks_PerDayMonthYear()
    {
        static double Day(int y, int m, int d) => (double)new DateTime(y, m, d).Ticks / TimeSpan.TicksPerDay;
        Assert.Equal(["2024-03-01", "2024-03-03", "2024-03-05", "2024-03-07"], AxisTicks.Dates(Day(2024, 3, 1), Day(2024, 3, 7), 4).Select(t => t.Label));
        Assert.Equal(["2024-02", "2024-04", "2024-06", "2024-08"], AxisTicks.Dates(Day(2024, 1, 15), Day(2024, 8, 20), 5).Select(t => t.Label));
        Assert.Equal(["2001", "2003", "2005", "2007", "2009"], AxisTicks.Dates(Day(2000, 6, 1), Day(2010, 6, 1), 6).Select(t => t.Label));
    }

    [Fact]
    public void DateX_IsTimeAxisWithDayNumbers()
    {
        var data = Build(new ChartSettings(ChartKind.Line, 0, [1], ChartAggregation.None, true), [Col("d", typeof(DateOnly)), Col("y", typeof(int))],
            [new DateOnly(2024, 1, 2), 1], [new DateOnly(2024, 1, 1), 2]);
        Assert.Equal(ChartXKind.Time, data.XKind);
        Assert.Equal(new DateOnly(2024, 1, 1).DayNumber, data.Series[0].Points[0].X);
        Assert.Equal("2024-01-01", data.Series[0].Points[0].Label);
    }

    [Fact]
    public void Points_AreCappedWithNotice()
    {
        var rows = Enumerable.Range(0, 25).Select(i => new object?[] { i, i }).ToArray();
        var data = ChartBuilder.Build(new TableSource([Col("x", typeof(int)), Col("y", typeof(int))], rows),
            new ChartSettings(ChartKind.Line, 0, [1], ChartAggregation.None, true), CancellationToken.None, 10);
        Assert.Equal(9, data.Series[0].Points.Count);
        Assert.NotNull(data.Notice);
    }

    [Fact]
    public void Pie_KeepsTwelveSlicesAndOther()
    {
        var rows = Enumerable.Range(1, 15).Select(i => new object?[] { "s" + i, i }).ToArray();
        var data = Build(new ChartSettings(ChartKind.Pie, 0, [1, 1], ChartAggregation.None, false), [Col("k", typeof(string)), Col("v", typeof(int))], rows);
        var points = data.Series.Single().Points;
        Assert.Equal(13, points.Count);
        Assert.Equal("s15", points[0].Label);
        Assert.Equal(1 + 2 + 3, points[^1].Y);
    }

    [Fact]
    public void BadSettings_GiveEmptyChart()
    {
        Assert.True(Build(new ChartSettings(ChartKind.Bar, 5, [1], ChartAggregation.None, false), [Col("a", typeof(string)), Col("b", typeof(int))]).IsEmpty);
        Assert.True(Build(new ChartSettings(ChartKind.Bar, 0, [], ChartAggregation.None, false), [Col("a", typeof(string)), Col("b", typeof(int))]).IsEmpty);
    }

    [Fact]
    public void Bar_Svg_IsDeterministic_AndEscaped()
    {
        var data = Build(new ChartSettings(ChartKind.Bar, 0, [1], ChartAggregation.None, false), [Col("k", typeof(string)), Col("v", typeof(int))], ["a<b", 2], ["c", 4]);
        var svg = ChartExporter.ToSvg(data, 200, 120);
        Assert.Equal(svg, ChartExporter.ToSvg(data, 200, 120));
        Assert.Equal(Golden, svg);
    }

    [Fact]
    public void Csv_IsLongForm()
    {
        var data = Build(new ChartSettings(ChartKind.Line, 0, [1], ChartAggregation.None, false), [Col("k", typeof(string)), Col("v", typeof(double))], ["a,b", 1.5]);
        Assert.Equal("x,series,y\r\n\"a,b\",v,1.5\r\n", ChartExporter.ToCsv(data));
    }

    [Fact]
    public async Task ViewModel_ComputesAfterSettingsChange()
    {
        var source = new TableSource([Col("k", typeof(string)), Col("v", typeof(int))], [["a", 1], ["b", 2]]);
        var vm = new ChartViewModel(source);
        vm.Settings = vm.Settings with { Kind = ChartKind.Line };
        await vm.RefreshAsync();
        Assert.Equal(ChartKind.Line, vm.Data.Kind);
        Assert.Equal(2, vm.Data.Series[0].Points.Count);
    }

    private static readonly string Golden = string.Join(
        "\n",
        "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"200\" height=\"120\" viewBox=\"0 0 200 120\" font-family=\"sans-serif\" font-size=\"11\">",
        "<rect width=\"200\" height=\"120\" fill=\"#FFFFFF\"/>",
        "<line x1=\"56\" y1=\"80\" x2=\"184\" y2=\"80\" stroke=\"#D9DBE2\"/>",
        "<text x=\"50\" y=\"84\" text-anchor=\"end\" fill=\"#16171C\">0</text>",
        "<line x1=\"56\" y1=\"64\" x2=\"184\" y2=\"64\" stroke=\"#D9DBE2\"/>",
        "<text x=\"50\" y=\"68\" text-anchor=\"end\" fill=\"#16171C\">1</text>",
        "<line x1=\"56\" y1=\"48\" x2=\"184\" y2=\"48\" stroke=\"#D9DBE2\"/>",
        "<text x=\"50\" y=\"52\" text-anchor=\"end\" fill=\"#16171C\">2</text>",
        "<line x1=\"56\" y1=\"32\" x2=\"184\" y2=\"32\" stroke=\"#D9DBE2\"/>",
        "<text x=\"50\" y=\"36\" text-anchor=\"end\" fill=\"#16171C\">3</text>",
        "<line x1=\"56\" y1=\"16\" x2=\"184\" y2=\"16\" stroke=\"#D9DBE2\"/>",
        "<text x=\"50\" y=\"20\" text-anchor=\"end\" fill=\"#16171C\">4</text>",
        "<line x1=\"88\" y1=\"80\" x2=\"88\" y2=\"84\" stroke=\"#16171C\"/>",
        "<text x=\"88\" y=\"98\" text-anchor=\"middle\" fill=\"#16171C\">a&lt;b</text>",
        "<line x1=\"152\" y1=\"80\" x2=\"152\" y2=\"84\" stroke=\"#16171C\"/>",
        "<text x=\"152\" y=\"98\" text-anchor=\"middle\" fill=\"#16171C\">c</text>",
        "<line x1=\"56\" y1=\"16\" x2=\"56\" y2=\"80\" stroke=\"#16171C\"/>",
        "<line x1=\"56\" y1=\"80\" x2=\"184\" y2=\"80\" stroke=\"#16171C\"/>",
        "<rect x=\"62.4\" y=\"48\" width=\"51.2\" height=\"32\" fill=\"#5B4CD6\"/>",
        "<rect x=\"126.4\" y=\"16\" width=\"51.2\" height=\"64\" fill=\"#5B4CD6\"/>",
        "</svg>") + "\n";
}
