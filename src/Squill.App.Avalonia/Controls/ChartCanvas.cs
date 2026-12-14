using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Squill.Presentation.Localization;
using Squill.Presentation.Results.Charts;

namespace Squill.App.Avalonia.Controls;

/// <summary>
/// Custom-drawn <see cref="ChartData"/>: axes with ticks, bars, lines, areas, dots or a pie, a legend and a tooltip with the value under the pointer.
/// The layout (margins, bar widths, tick stride) is the one of <see cref="ChartExporter"/>, so the picture and its SVG export agree.
/// </summary>
public sealed class ChartCanvas : Control
{
    private const double Left = 56;
    private const double Right = 16;
    private const double Bottom = 40;
    private const double HitHalf = 8;

    private static readonly Typeface Face = new(Typeface.Default.FontFamily);

    private readonly List<Hit> _hits = [];
    private readonly List<Slice> _slices = [];
    private ChartData? _data;
    private Palette? _palette;
    private Point? _pointer;

    /// <summary>Creates the canvas.</summary>
    public ChartCanvas()
    {
        ClipToBounds = true;
        ActualThemeVariantChanged += (_, _) =>
        {
            _palette = null;
            InvalidateVisual();
        };
    }

    /// <summary>Gets or sets the chart drawn; <see langword="null"/> or an empty chart shows a sentence instead.</summary>
    public ChartData? Data
    {
        get => _data;
        set
        {
            _data = value;
            InvalidateVisual();
        }
    }

    /// <summary>Gets the tooltip texts of the marks drawn by the last render (for tests).</summary>
    internal IReadOnlyList<string> MarkTexts => [.. _hits.Select(h => h.Text), .. _slices.Select(s => s.Text)];

    /// <inheritdoc />
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        _pointer = e.GetPosition(this);
        InvalidateVisual();
    }

    /// <inheritdoc />
    protected override void OnPointerExited(PointerEventArgs e)
    {
        _pointer = null;
        InvalidateVisual();
    }

    /// <inheritdoc />
    public override void Render(DrawingContext context)
    {
        var p = _palette ??= ResolvePalette();
        double width = Bounds.Width, height = Bounds.Height;
        context.DrawRectangle(p.Background, null, new Rect(0, 0, width, height));
        _hits.Clear();
        _slices.Clear();
        if (_data is not { IsEmpty: false } d)
        {
            Text(context, UiText.Get("chart.empty"), 16, 16, p.Fg2);
            return;
        }

        if (d.Kind == ChartKind.Pie)
            DrawPie(context, d, width, height, p);
        else
        {
            var top = d.Series.Count > 1 ? 32d : 16d;
            var plot = new Rect(Left, top, Math.Max(1, width - Left - Right), Math.Max(1, height - top - Bottom));
            DrawAxes(context, d, plot, p);
            DrawMarks(context, d, plot, p);
            DrawLegend(context, d, top, p);
        }

        if (d.Notice is { } notice)
            Text(context, notice, 12, height - 20, p.Fg2);
        DrawTooltip(context, width, p);
    }

    private static void Text(DrawingContext context, string text, double x, double y, IBrush brush, double boxWidth = 0, TextAlignment align = TextAlignment.Left)
    {
        var formatted = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face, 11, brush);
        if (boxWidth > 0)
        {
            formatted.MaxTextWidth = boxWidth;
            formatted.TextAlignment = align;
        }

        context.DrawText(formatted, new Point(x, y));
    }

    private static double PX(ChartData d, Rect plot, double x) => plot.X + ((x - d.XMin) / (d.XMax - d.XMin) * plot.Width);

    private static double PY(ChartData d, Rect plot, double y) => plot.Y + plot.Height - ((y - d.YMin) / (d.YMax - d.YMin) * plot.Height);

    private static void DrawAxes(DrawingContext context, ChartData d, Rect plot, Palette p)
    {
        foreach (var t in d.YTicks)
        {
            var y = PY(d, plot, t.Value);
            context.DrawLine(p.GridPen, new Point(plot.X, y), new Point(plot.Right, y));
            Text(context, t.Label, 0, y - 8, p.Fg2, plot.X - 6, TextAlignment.Right);
        }

        var baseline = plot.Bottom;
        IEnumerable<AxisTick> xTicks = d.XTicks;
        if (d.XKind == ChartXKind.Category)
        {
            var stride = Math.Max(1, (int)Math.Ceiling(d.XLabels.Count / Math.Max(1, plot.Width / 60)));
            xTicks = d.XLabels.Select((l, i) => new AxisTick(i, l)).Where((_, i) => i % stride == 0);
        }

        foreach (var t in xTicks)
        {
            var x = PX(d, plot, t.Value);
            context.DrawLine(p.AxisPen, new Point(x, baseline), new Point(x, baseline + 4));
            Text(context, t.Label, x - 30, baseline + 6, p.Fg2, 60, TextAlignment.Center);
        }

        context.DrawLine(p.AxisPen, new Point(plot.X, plot.Y), new Point(plot.X, baseline));
        context.DrawLine(p.AxisPen, new Point(plot.X, baseline), new Point(plot.Right, baseline));
    }

    private void DrawMarks(DrawingContext context, ChartData d, Rect plot, Palette p)
    {
        var zero = PY(d, plot, Math.Clamp(0, d.YMin, d.YMax));
        for (var s = 0; s < d.Series.Count; s++)
        {
            var color = p.Series[s % p.Series.Length];
            var series = d.Series[s];
            switch (d.Kind)
            {
                case ChartKind.Bar:
                    var slot = plot.Width / Math.Max(1, d.XLabels.Count);
                    var barW = slot * 0.8 / d.Series.Count;
                    foreach (var pt in series.Points)
                    {
                        var x = PX(d, plot, pt.X) - (slot * 0.4) + (s * barW);
                        var y = PY(d, plot, pt.Y);
                        var rect = new Rect(x, Math.Min(y, zero), barW, Math.Abs(zero - y));
                        context.DrawRectangle(color, null, rect);
                        _hits.Add(new Hit(rect.X, rect.Y, rect.Width, Math.Max(rect.Height, 2), Tip(series, pt)));
                    }

                    break;
                case ChartKind.Scatter:
                    foreach (var pt in series.Points)
                    {
                        var c = new Point(PX(d, plot, pt.X), PY(d, plot, pt.Y));
                        context.DrawEllipse(color, null, c, 3, 3);
                        _hits.Add(new Hit(c.X - HitHalf, c.Y - HitHalf, 2 * HitHalf, 2 * HitHalf, Tip(series, pt)));
                    }

                    break;
                default:
                    DrawLine(context, d, plot, series, color, zero);
                    break;
            }
        }
    }

    private void DrawLine(DrawingContext context, ChartData d, Rect plot, ChartSeries series, IBrush color, double zero)
    {
        if (series.Points.Count == 0)
            return;
        var pts = series.Points.Select(pt => new Point(PX(d, plot, pt.X), PY(d, plot, pt.Y))).ToArray();
        var pen = new Pen(color, 2);
        if (d.Kind == ChartKind.Area)
        {
            var area = new StreamGeometry();
            using (var g = area.Open())
            {
                g.BeginFigure(new Point(pts[0].X, zero), true);
                foreach (var v in pts)
                    g.LineTo(v);
                g.LineTo(new Point(pts[^1].X, zero));
                g.EndFigure(true);
            }

            var translucent = ((ISolidColorBrush)color).Color;
            context.DrawGeometry(new SolidColorBrush(translucent, 0.3), null, area);
        }

        for (var i = 1; i < pts.Length; i++)
            context.DrawLine(pen, pts[i - 1], pts[i]);
        for (var i = 0; i < pts.Length; i++)
        {
            if (pts.Length <= 200)
                context.DrawEllipse(color, null, pts[i], 2.5, 2.5);
            _hits.Add(new Hit(pts[i].X - HitHalf, pts[i].Y - HitHalf, 2 * HitHalf, 2 * HitHalf, Tip(series, series.Points[i])));
        }
    }

    private static string Tip(ChartSeries series, ChartPoint pt) => series.Name + "\n" + pt.Label + " = " + AxisTicks.Format(pt.Y);

    private static void DrawLegend(DrawingContext context, ChartData d, double top, Palette p)
    {
        if (d.Series.Count < 2)
            return;
        var x = Left;
        for (var s = 0; s < d.Series.Count; s++)
        {
            context.DrawRectangle(p.Series[s % p.Series.Length], null, new Rect(x, top - 22, 10, 10));
            Text(context, d.Series[s].Name, x + 14, top - 24, p.Fg);
            x += 24 + (d.Series[s].Name.Length * 6.5);
        }
    }

    private void DrawPie(DrawingContext context, ChartData d, double width, double height, Palette p)
    {
        var points = d.Series[0].Points;
        var total = points.Sum(pt => pt.Y);
        if (!(total > 0))
            return;
        var centre = new Point(width * 0.4, height / 2);
        var r = Math.Min(width * 0.4, height / 2) - 16;
        if (r < 4)
            return;
        var legendX = centre.X + r + 24;
        var angle = -Math.PI / 2;
        for (var i = 0; i < points.Count; i++)
        {
            var color = p.Series[i % p.Series.Length];
            var sweep = points[i].Y / total * 2 * Math.PI;
            var percent = AxisTicks.Format(Math.Round(points[i].Y / total * 100, 1));
            if (points.Count == 1)
                context.DrawEllipse(color, null, centre, r, r);
            else
            {
                var path = new StreamGeometry();
                using (var g = path.Open())
                {
                    g.BeginFigure(centre, true);
                    g.LineTo(new Point(centre.X + (Math.Cos(angle) * r), centre.Y + (Math.Sin(angle) * r)));
                    g.ArcTo(new Point(centre.X + (Math.Cos(angle + sweep) * r), centre.Y + (Math.Sin(angle + sweep) * r)), new Size(r, r), 0, sweep > Math.PI, SweepDirection.Clockwise);
                    g.EndFigure(true);
                }

                context.DrawGeometry(color, new Pen(p.Background, 1), path);
            }

            _slices.Add(new Slice(centre, r, angle, sweep, points[i].Label + " = " + AxisTicks.Format(points[i].Y) + " (" + percent + "%)"));
            angle += sweep;
            var ly = 24 + (i * 18);
            context.DrawRectangle(color, null, new Rect(legendX, ly - 9, 10, 10));
            Text(context, points[i].Label + " (" + percent + "%)", legendX + 14, ly - 10, p.Fg);
        }
    }

    private void DrawTooltip(DrawingContext context, double width, Palette p)
    {
        if (_pointer is not { } at)
            return;
        string? text = null;
        foreach (var h in _hits)
        {
            if (at.X >= h.X && at.X <= h.X + h.W && at.Y >= h.Y && at.Y <= h.Y + h.H)
                text = h.Text;
        }

        foreach (var s in _slices)
        {
            var dx = at.X - s.Centre.X;
            var dy = at.Y - s.Centre.Y;
            if (Math.Sqrt((dx * dx) + (dy * dy)) > s.Radius)
                continue;
            var rel = (Math.Atan2(dy, dx) - s.Start) % (2 * Math.PI);
            if (rel < 0)
                rel += 2 * Math.PI;
            if (rel <= s.Sweep)
                text = s.Text;
        }

        if (text is null)
            return;
        var formatted = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face, 11, p.Fg);
        var x = Math.Min(at.X + 12, Math.Max(0, width - formatted.Width - 16));
        var y = at.Y + 14;
        var rect = new Rect(x, y, formatted.Width + 12, formatted.Height + 8);
        context.DrawRectangle(p.Tooltip, p.GridPen, rect, 4, 4);
        context.DrawText(formatted, new Point(x + 6, y + 4));
    }

    private Palette ResolvePalette()
    {
        IBrush Get(string name) => this.TryFindResource(name, ActualThemeVariant, out var value) && value is IBrush b ? b : Brushes.Gray;
        return new Palette(Get("SquillBgBaseBrush"), Get("SquillFgBrush"), Get("SquillFg2Brush"), Get("SquillBorderSubtleBrush"), Get("SquillBgOverlayBrush"), [.. Enumerable.Range(1, 8).Select(i => Get($"SquillChart{i}Brush"))]);
    }

    private sealed record Hit(double X, double Y, double W, double H, string Text);

    private sealed record Slice(Point Centre, double Radius, double Start, double Sweep, string Text);

    private sealed class Palette(IBrush background, IBrush fg, IBrush fg2, IBrush grid, IBrush tooltip, IBrush[] series)
    {
        public IBrush Background { get; } = background;

        public IBrush Fg { get; } = fg;

        public IBrush Fg2 { get; } = fg2;

        public IBrush Tooltip { get; } = tooltip;

        public IBrush[] Series { get; } = series;

        public Pen GridPen { get; } = new(grid, 1);

        public Pen AxisPen { get; } = new(fg2, 1);
    }
}
