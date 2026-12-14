using System.Globalization;
using System.Security;
using System.Text;

namespace Squill.Presentation.Results.Charts;

/// <summary>Writes a <see cref="ChartData"/> as a standalone SVG picture or as CSV.</summary>
public static class ChartExporter
{
    private const double Left = 56;
    private const double Right = 16;
    private const double Bottom = 40;
    private const double FontSize = 11;

    // Categorical palette, readable on both backgrounds.
    private static readonly string[] Palette = ["#5B4CD6", "#E07A1F", "#1F9E89", "#D6455D", "#3B82C4", "#8A9A1F", "#B04FB0", "#7A7F8E"];

    /// <summary>Draws the chart.</summary>
    /// <param name="data">The chart to draw.</param>
    /// <param name="width">The picture width in pixels.</param>
    /// <param name="height">The picture height in pixels.</param>
    /// <param name="dark">Whether to use the dark palette.</param>
    /// <returns>The SVG text; the same input always gives the same string.</returns>
    public static string ToSvg(ChartData data, double width = 640, double height = 400, bool dark = false)
    {
        ArgumentNullException.ThrowIfNull(data);
        var (back, text, grid) = dark ? ("#1A1B20", "#E8E9EE", "#454852") : ("#FFFFFF", "#16171C", "#D9DBE2");
        var sb = new StringBuilder();
        sb.Append(CultureInfo.InvariantCulture, $"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{N(width)}\" height=\"{N(height)}\" viewBox=\"0 0 {N(width)} {N(height)}\" font-family=\"sans-serif\" font-size=\"{N(FontSize)}\">\n");
        sb.Append(CultureInfo.InvariantCulture, $"<rect width=\"{N(width)}\" height=\"{N(height)}\" fill=\"{back}\"/>\n");
        if (!data.IsEmpty)
        {
            var top = data.Series.Count > 1 && data.Kind != ChartKind.Pie ? 32 : 16;
            var plot = new Plot(Left, top, width - Left - Right, height - top - Bottom, data);
            if (data.Kind == ChartKind.Pie)
                Pie(sb, data, width, height, text, back);
            else
            {
                Axes(sb, plot, data, text, grid);
                Marks(sb, plot, data);
                Legend(sb, data, top, text);
            }
        }

        sb.Append("</svg>\n");
        return sb.ToString();
    }

    /// <summary>Writes the points as CSV (RFC 4180, <c>\r\n</c> line ends) in long form.</summary>
    /// <param name="data">The chart.</param>
    /// <returns>A header <c>x,series,y</c> then one row per point.</returns>
    public static string ToCsv(ChartData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        var line = new StringBuilder("x,series,y\r\n");
        foreach (var series in data.Series)
        {
            foreach (var p in series.Points)
            {
                CsvResultExporter.AppendField(line, p.Label);
                line.Append(',');
                CsvResultExporter.AppendField(line, series.Name);
                line.Append(',').Append(AxisTicks.Format(p.Y)).Append("\r\n");
            }
        }

        return line.ToString();
    }

    private readonly record struct Plot(double X, double Y, double W, double H, ChartData Data)
    {
        internal double PX(double x) => X + (x - Data.XMin) / (Data.XMax - Data.XMin) * W;

        internal double PY(double y) => Y + H - (y - Data.YMin) / (Data.YMax - Data.YMin) * H;
    }

    private static void Axes(StringBuilder sb, Plot p, ChartData d, string text, string grid)
    {
        foreach (var t in d.YTicks)
        {
            var y = p.PY(t.Value);
            sb.Append(CultureInfo.InvariantCulture, $"<line x1=\"{N(p.X)}\" y1=\"{N(y)}\" x2=\"{N(p.X + p.W)}\" y2=\"{N(y)}\" stroke=\"{grid}\"/>\n");
            sb.Append(CultureInfo.InvariantCulture, $"<text x=\"{N(p.X - 6)}\" y=\"{N(y + 4)}\" text-anchor=\"end\" fill=\"{text}\">{Esc(t.Label)}</text>\n");
        }

        var baseline = p.Y + p.H;
        var xTicks = d.XKind == ChartXKind.Category ? CategoryTicks(d, p.W) : d.XTicks;
        foreach (var t in xTicks)
        {
            var x = p.PX(t.Value);
            sb.Append(CultureInfo.InvariantCulture, $"<line x1=\"{N(x)}\" y1=\"{N(baseline)}\" x2=\"{N(x)}\" y2=\"{N(baseline + 4)}\" stroke=\"{text}\"/>\n");
            sb.Append(CultureInfo.InvariantCulture, $"<text x=\"{N(x)}\" y=\"{N(baseline + 18)}\" text-anchor=\"middle\" fill=\"{text}\">{Esc(t.Label)}</text>\n");
        }

        sb.Append(CultureInfo.InvariantCulture, $"<line x1=\"{N(p.X)}\" y1=\"{N(p.Y)}\" x2=\"{N(p.X)}\" y2=\"{N(baseline)}\" stroke=\"{text}\"/>\n");
        sb.Append(CultureInfo.InvariantCulture, $"<line x1=\"{N(p.X)}\" y1=\"{N(baseline)}\" x2=\"{N(p.X + p.W)}\" y2=\"{N(baseline)}\" stroke=\"{text}\"/>\n");
    }

    private static List<AxisTick> CategoryTicks(ChartData d, double width)
    {
        var stride = Math.Max(1, (int)Math.Ceiling(d.XLabels.Count / Math.Max(1, width / 60)));
        return [.. d.XLabels.Select((l, i) => new AxisTick(i, l)).Where((_, i) => i % stride == 0)];
    }

    private static void Marks(StringBuilder sb, Plot p, ChartData d)
    {
        var zero = p.PY(Math.Clamp(0, d.YMin, d.YMax));
        for (var s = 0; s < d.Series.Count; s++)
        {
            var color = Palette[s % Palette.Length];
            var points = d.Series[s].Points;
            switch (d.Kind)
            {
                case ChartKind.Bar:
                    var slot = p.W / d.XLabels.Count;
                    var barW = slot * 0.8 / d.Series.Count;
                    foreach (var pt in points)
                    {
                        var x = p.PX(pt.X) - slot * 0.4 + s * barW;
                        var y = p.PY(pt.Y);
                        sb.Append(CultureInfo.InvariantCulture, $"<rect x=\"{N(x)}\" y=\"{N(Math.Min(y, zero))}\" width=\"{N(barW)}\" height=\"{N(Math.Abs(zero - y))}\" fill=\"{color}\"/>\n");
                    }

                    break;
                case ChartKind.Scatter:
                    foreach (var pt in points)
                        sb.Append(CultureInfo.InvariantCulture, $"<circle cx=\"{N(p.PX(pt.X))}\" cy=\"{N(p.PY(pt.Y))}\" r=\"3\" fill=\"{color}\"/>\n");
                    break;
                default:
                    var path = string.Join(' ', points.Select(pt => $"{N(p.PX(pt.X))},{N(p.PY(pt.Y))}"));
                    if (d.Kind == ChartKind.Area && points.Count > 0)
                        sb.Append(CultureInfo.InvariantCulture, $"<polygon points=\"{N(p.PX(points[0].X))},{N(zero)} {path} {N(p.PX(points[^1].X))},{N(zero)}\" fill=\"{color}\" fill-opacity=\"0.3\"/>\n");
                    sb.Append(CultureInfo.InvariantCulture, $"<polyline points=\"{path}\" fill=\"none\" stroke=\"{color}\" stroke-width=\"2\"/>\n");
                    break;
            }
        }
    }

    private static void Legend(StringBuilder sb, ChartData d, double top, string text)
    {
        if (d.Series.Count < 2)
            return;
        var x = Left;
        for (var s = 0; s < d.Series.Count; s++)
        {
            sb.Append(CultureInfo.InvariantCulture, $"<rect x=\"{N(x)}\" y=\"{N(top - 22)}\" width=\"10\" height=\"10\" fill=\"{Palette[s % Palette.Length]}\"/>\n");
            sb.Append(CultureInfo.InvariantCulture, $"<text x=\"{N(x + 14)}\" y=\"{N(top - 13)}\" fill=\"{text}\">{Esc(d.Series[s].Name)}</text>\n");
            x += 24 + d.Series[s].Name.Length * 6.5;
        }
    }

    private static void Pie(StringBuilder sb, ChartData d, double width, double height, string text, string back)
    {
        var points = d.Series[0].Points;
        var total = points.Sum(p => p.Y);
        var (cx, cy) = (width * 0.4, height / 2);
        var r = Math.Min(width * 0.4, height / 2) - 16;
        var angle = -Math.PI / 2;
        for (var i = 0; i < points.Count; i++)
        {
            var color = Palette[i % Palette.Length];
            var sweep = points[i].Y / total * 2 * Math.PI;
            if (points.Count == 1)
                sb.Append(CultureInfo.InvariantCulture, $"<circle cx=\"{N(cx)}\" cy=\"{N(cy)}\" r=\"{N(r)}\" fill=\"{color}\"/>\n");
            else
            {
                var (x1, y1) = (cx + r * Math.Cos(angle), cy + r * Math.Sin(angle));
                var (x2, y2) = (cx + r * Math.Cos(angle + sweep), cy + r * Math.Sin(angle + sweep));
                var large = sweep > Math.PI ? 1 : 0;
                sb.Append(CultureInfo.InvariantCulture, $"<path d=\"M{N(cx)},{N(cy)} L{N(x1)},{N(y1)} A{N(r)},{N(r)} 0 {large} 1 {N(x2)},{N(y2)} Z\" fill=\"{color}\" stroke=\"{back}\"/>\n");
            }

            angle += sweep;
            var ly = 24 + i * 18;
            sb.Append(CultureInfo.InvariantCulture, $"<rect x=\"{N(width * 0.8)}\" y=\"{N(ly - 9)}\" width=\"10\" height=\"10\" fill=\"{color}\"/>\n");
            sb.Append(CultureInfo.InvariantCulture, $"<text x=\"{N(width * 0.8 + 14)}\" y=\"{N(ly)}\" fill=\"{text}\">{Esc(points[i].Label)} ({AxisTicks.Format(Math.Round(points[i].Y / total * 100, 1))}%)</text>\n");
        }
    }

    private static string N(double v)
    {
        var s = Math.Round(v, 2).ToString("0.##", CultureInfo.InvariantCulture);
        return s == "-0" ? "0" : s;
    }

    private static string Esc(string s) => SecurityElement.Escape(s) ?? string.Empty;
}
