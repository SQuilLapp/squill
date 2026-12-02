using System.Numerics;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Geometry;
using Microsoft.Graphics.Canvas.Text;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Squill.Presentation.Localization;
using Squill.Presentation.Results.Charts;
using Windows.Foundation;
using Windows.UI;

namespace Squill.App.WinUI.Controls;

/// <summary>
/// Custom-drawn <see cref="ChartData"/> on Win2D: axes with ticks, bars, lines, areas, dots or a pie, a legend and a tooltip with the value under the pointer.
/// The layout (margins, bar widths, tick stride) is the one of <see cref="ChartExporter"/>, so the picture and its SVG export agree.
/// </summary>
public sealed partial class ChartCanvas : Grid
{
    private const float Left = 56;
    private const float Right = 16;
    private const float Bottom = 40;
    private const float HitHalf = 8;

    private readonly CanvasControl _canvas = new();
    private readonly List<Hit> _hits = [];
    private readonly List<Slice> _slices = [];
    private ChartData? _data;
    private Palette? _palette;
    private Vector2? _pointer;

    /// <summary>Creates the canvas.</summary>
    public ChartCanvas()
    {
        Children.Add(_canvas);
        _canvas.Draw += OnDraw;
        _canvas.PointerMoved += (_, e) =>
        {
            var p = e.GetCurrentPoint(_canvas).Position;
            _pointer = new Vector2((float)p.X, (float)p.Y);
            _canvas.Invalidate();
        };
        _canvas.PointerExited += (_, _) =>
        {
            _pointer = null;
            _canvas.Invalidate();
        };
        _canvas.ActualThemeChanged += (_, _) =>
        {
            _palette = null;
            _canvas.Invalidate();
        };
        _canvas.Unloaded += (_, _) => _canvas.RemoveFromVisualTree();
    }

    /// <summary>Gets or sets the chart drawn; <see langword="null"/> or an empty chart shows a sentence instead.</summary>
    public ChartData? Data
    {
        get => _data;
        set
        {
            _data = value;
            _canvas.Invalidate();
        }
    }

    private void OnDraw(CanvasControl sender, CanvasDrawEventArgs args)
    {
        var ds = args.DrawingSession;
        var p = _palette ??= ResolvePalette();
        ds.Clear(p.Background);
        _hits.Clear();
        _slices.Clear();
        float width = (float)sender.ActualWidth, height = (float)sender.ActualHeight;
        using var left = new CanvasTextFormat { FontSize = 11 };
        using var centre = new CanvasTextFormat { FontSize = 11, HorizontalAlignment = CanvasHorizontalAlignment.Center };
        using var right = new CanvasTextFormat { FontSize = 11, HorizontalAlignment = CanvasHorizontalAlignment.Right };
        if (_data is not { IsEmpty: false } d)
        {
            ds.DrawText(UiText.Get("chart.empty"), 16, 16, p.Fg2, left);
            return;
        }

        if (d.Kind == ChartKind.Pie)
            DrawPie(ds, d, width, height, p, left);
        else
        {
            var top = d.Series.Count > 1 ? 32f : 16f;
            var plot = new Rect(Left, top, Math.Max(1, width - Left - Right), Math.Max(1, height - top - Bottom));
            DrawAxes(ds, d, plot, p, centre, right);
            DrawMarks(ds, d, plot, p);
            DrawLegend(ds, d, top, p, left);
        }

        if (d.Notice is { } notice)
            ds.DrawText(notice, 12, height - 16, p.Fg2, left);
        DrawTooltip(ds, width, p, left);
    }

    private static float PX(ChartData d, Rect plot, double x) => (float)(plot.X + ((x - d.XMin) / (d.XMax - d.XMin) * plot.Width));

    private static float PY(ChartData d, Rect plot, double y) => (float)(plot.Y + plot.Height - ((y - d.YMin) / (d.YMax - d.YMin) * plot.Height));

    private static void DrawAxes(CanvasDrawingSession ds, ChartData d, Rect plot, Palette p, CanvasTextFormat centre, CanvasTextFormat right)
    {
        foreach (var t in d.YTicks)
        {
            var y = PY(d, plot, t.Value);
            ds.DrawLine((float)plot.X, y, (float)(plot.X + plot.Width), y, p.Grid, 1);
            ds.DrawText(t.Label, new Rect(0, y - 8, plot.X - 6, 16), p.Fg2, right);
        }

        var baseline = (float)(plot.Y + plot.Height);
        IEnumerable<AxisTick> xTicks = d.XTicks;
        if (d.XKind == ChartXKind.Category)
        {
            var stride = Math.Max(1, (int)Math.Ceiling(d.XLabels.Count / Math.Max(1, plot.Width / 60)));
            xTicks = d.XLabels.Select((l, i) => new AxisTick(i, l)).Where((_, i) => i % stride == 0);
        }

        foreach (var t in xTicks)
        {
            var x = PX(d, plot, t.Value);
            ds.DrawLine(x, baseline, x, baseline + 4, p.Fg2, 1);
            ds.DrawText(t.Label, new Rect(x - 30, baseline + 6, 60, 16), p.Fg2, centre);
        }

        ds.DrawLine((float)plot.X, (float)plot.Y, (float)plot.X, baseline, p.Fg2, 1);
        ds.DrawLine((float)plot.X, baseline, (float)(plot.X + plot.Width), baseline, p.Fg2, 1);
    }

    private void DrawMarks(CanvasDrawingSession ds, ChartData d, Rect plot, Palette p)
    {
        var zero = PY(d, plot, Math.Clamp(0, d.YMin, d.YMax));
        for (var s = 0; s < d.Series.Count; s++)
        {
            var color = p.Series[s % p.Series.Length];
            var series = d.Series[s];
            switch (d.Kind)
            {
                case ChartKind.Bar:
                    var slot = (float)plot.Width / Math.Max(1, d.XLabels.Count);
                    var barW = slot * 0.8f / d.Series.Count;
                    foreach (var pt in series.Points)
                    {
                        var x = PX(d, plot, pt.X) - (slot * 0.4f) + (s * barW);
                        var y = PY(d, plot, pt.Y);
                        var rect = new Rect(x, Math.Min(y, zero), barW, Math.Abs(zero - y));
                        ds.FillRectangle(rect, color);
                        _hits.Add(new Hit(rect.X, rect.Y, rect.Width, Math.Max(rect.Height, 2), Tip(series, pt)));
                    }

                    break;
                case ChartKind.Scatter:
                    foreach (var pt in series.Points)
                    {
                        var c = new Vector2(PX(d, plot, pt.X), PY(d, plot, pt.Y));
                        ds.FillCircle(c, 3, color);
                        _hits.Add(new Hit(c.X - HitHalf, c.Y - HitHalf, 2 * HitHalf, 2 * HitHalf, Tip(series, pt)));
                    }

                    break;
                default:
                    DrawLine(ds, d, plot, series, color, zero);
                    break;
            }
        }
    }

    private void DrawLine(CanvasDrawingSession ds, ChartData d, Rect plot, ChartSeries series, Color color, float zero)
    {
        if (series.Points.Count == 0)
            return;
        var pts = series.Points.Select(pt => new Vector2(PX(d, plot, pt.X), PY(d, plot, pt.Y))).ToArray();
        if (d.Kind == ChartKind.Area)
        {
            using var area = new CanvasPathBuilder(ds);
            area.BeginFigure(pts[0].X, zero);
            foreach (var v in pts)
                area.AddLine(v);
            area.AddLine(pts[^1].X, zero);
            area.EndFigure(CanvasFigureLoop.Closed);
            using var geometry = CanvasGeometry.CreatePath(area);
            var translucent = color;
            translucent.A = 77;
            ds.FillGeometry(geometry, translucent);
        }

        for (var i = 1; i < pts.Length; i++)
            ds.DrawLine(pts[i - 1], pts[i], color, 2);
        for (var i = 0; i < pts.Length; i++)
        {
            if (pts.Length <= 200)
                ds.FillCircle(pts[i], 2.5f, color);
            _hits.Add(new Hit(pts[i].X - HitHalf, pts[i].Y - HitHalf, 2 * HitHalf, 2 * HitHalf, Tip(series, series.Points[i])));
        }
    }

    private static string Tip(ChartSeries series, ChartPoint pt) => series.Name + "\n" + pt.Label + " = " + AxisTicks.Format(pt.Y);

    private static void DrawLegend(CanvasDrawingSession ds, ChartData d, float top, Palette p, CanvasTextFormat format)
    {
        if (d.Series.Count < 2)
            return;
        var x = Left;
        for (var s = 0; s < d.Series.Count; s++)
        {
            ds.FillRectangle(x, top - 22, 10, 10, p.Series[s % p.Series.Length]);
            ds.DrawText(d.Series[s].Name, x + 14, top - 24, p.Fg, format);
            x += 24 + (d.Series[s].Name.Length * 6.5f);
        }
    }

    private void DrawPie(CanvasDrawingSession ds, ChartData d, float width, float height, Palette p, CanvasTextFormat format)
    {
        var points = d.Series[0].Points;
        var total = points.Sum(pt => pt.Y);
        if (!(total > 0))
            return;
        var centre = new Vector2(width * 0.4f, height / 2);
        var r = Math.Min(width * 0.4f, height / 2) - 16;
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
                ds.FillCircle(centre, r, color);
            else
            {
                using var path = new CanvasPathBuilder(ds);
                path.BeginFigure(centre);
                path.AddLine(centre + new Vector2((float)Math.Cos(angle), (float)Math.Sin(angle)) * r);
                path.AddArc(centre + new Vector2((float)Math.Cos(angle + sweep), (float)Math.Sin(angle + sweep)) * r, r, r, 0, CanvasSweepDirection.Clockwise, sweep > Math.PI ? CanvasArcSize.Large : CanvasArcSize.Small);
                path.EndFigure(CanvasFigureLoop.Closed);
                using var geometry = CanvasGeometry.CreatePath(path);
                ds.FillGeometry(geometry, color);
                ds.DrawGeometry(geometry, p.Background, 1);
            }

            _slices.Add(new Slice(centre, r, angle, sweep, points[i].Label + " = " + AxisTicks.Format(points[i].Y) + " (" + percent + "%)"));
            angle += sweep;
            var ly = 24 + (i * 18);
            ds.FillRectangle(legendX, ly - 9, 10, 10, color);
            ds.DrawText(points[i].Label + " (" + percent + "%)", legendX + 14, ly - 10, p.Fg, format);
        }
    }

    private void DrawTooltip(CanvasDrawingSession ds, float width, Palette p, CanvasTextFormat format)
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
            var delta = at - s.Centre;
            if (delta.Length() > s.Radius)
                continue;
            var a = Math.Atan2(delta.Y, delta.X);
            var rel = (a - s.Start) % (2 * Math.PI);
            if (rel < 0)
                rel += 2 * Math.PI;
            if (rel <= s.Sweep)
                text = s.Text;
        }

        if (text is null)
            return;
        using var layout = new CanvasTextLayout(ds, text, format, 400, 200);
        var box = layout.LayoutBounds;
        var x = Math.Min(at.X + 12, Math.Max(0, width - (float)box.Width - 16));
        var y = at.Y + 14;
        var rect = new Rect(x, y, box.Width + 12, box.Height + 8);
        ds.FillRoundedRectangle(rect, 4, 4, p.Tooltip);
        ds.DrawRoundedRectangle(rect, 4, 4, p.Grid, 1);
        ds.DrawTextLayout(layout, x + 6, y + 4, p.Fg);
    }

    private Palette ResolvePalette()
    {
        var key = _canvas.ActualTheme == ElementTheme.Light ? "Light" : "Default";
        var theme = DataGridCanvas.FindThemeDictionary(Application.Current.Resources, key)!;
        Color Get(string name) => (Color)theme[name];
        var series = Enumerable.Range(1, 8).Select(i => Get($"SquillChart{i}Color")).ToArray();
        return new Palette(Get("SquillBgBaseColor"), Get("SquillFgColor"), Get("SquillFg2Color"), Get("SquillBorderSubtleColor"), Get("SquillBgOverlayColor"), series);
    }

    private sealed record Hit(double X, double Y, double W, double H, string Text);

    private sealed record Slice(Vector2 Centre, float Radius, double Start, double Sweep, string Text);

    private sealed record Palette(Color Background, Color Fg, Color Fg2, Color Grid, Color Tooltip, Color[] Series);
}
