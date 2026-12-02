using System.ComponentModel;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Squill.Presentation.Results;

namespace Squill.App.Avalonia.Controls;

/// <summary>
/// Custom-drawn shapes of a <see cref="GeometryPreviewViewModel"/>: filled polygons, outlines, lines, points and a scale bar for
/// <see cref="GeoProjection.WebMercator"/>. The model owns zoom and centre; the canvas turns wheel, drag and click into model calls.
/// </summary>
public sealed class GeometryCanvas : Control
{
    private const double Pad = 16;
    private const double DragThreshold = 3;
    private const double PointRadius = 3.5;
    private const double HitSlop = 6;
    private const double MetersPerDegree = 111_319.49;

    private static readonly Typeface Face = new(Typeface.Default.FontFamily);

    private GeometryPreviewViewModel? _model;
    private List<Shape>? _shapes;
    private Palette? _palette;
    private Point _pressed;
    private Point _last;
    private bool _panning;
    private bool _moved;

    /// <summary>Creates the canvas.</summary>
    public GeometryCanvas()
    {
        ClipToBounds = true;
        Focusable = true;
        ActualThemeVariantChanged += (_, _) =>
        {
            _palette = null;
            InvalidateVisual();
        };
    }

    /// <summary>Gets or sets the shapes drawn; a new model rebuilds the cached geometry.</summary>
    public GeometryPreviewViewModel? Model
    {
        get => _model;
        set
        {
            if (ReferenceEquals(_model, value))
                return;
            _model?.PropertyChanged -= OnModelChanged;
            _model = value;
            _model?.PropertyChanged += OnModelChanged;
            _shapes = null;
            InvalidateVisual();
        }
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e) => InvalidateVisual();

    // The geometry is built once per model, relative to the middle of the data (precision), and drawn under a transform: zoom never rebuilds it.
    private static List<Shape> BuildShapes(GeometryPreviewViewModel model)
    {
        var (originX, originY) = Origin(model);
        Point At(GeoPoint p)
        {
            var q = model.Project(p);
            return new Point(q.X - originX, q.Y - originY);
        }

        var shapes = new List<Shape>();
        foreach (var feature in model.DrawnFeatures)
        {
            var area = new StreamGeometry();
            var line = new StreamGeometry();
            var points = new List<Point>();
            var hasArea = false;
            var hasLine = false;
            using (var a = area.Open())
            using (var l = line.Open())
            {
                // Even-odd leaves a hole where a ring lies inside another.
                a.SetFillRule(FillRule.EvenOdd);
                Collect(feature.Geometry, At, a, l, points, ref hasArea, ref hasLine);
            }

            shapes.Add(new Shape(feature, hasArea ? area : null, hasLine ? line : null, [.. points]));
        }

        return shapes;
    }

    private static void Collect(GeoGeometry g, Func<GeoPoint, Point> at, StreamGeometryContext area, StreamGeometryContext line, List<Point> points, ref bool hasArea, ref bool hasLine)
    {
        points.AddRange(g.Points.Select(at));
        foreach (var path in g.Lines)
            hasLine |= Figure(line, path, false, at);
        foreach (var polygon in g.Polygons)
        {
            foreach (var ring in polygon.Rings)
                hasArea |= Figure(area, ring, true, at);
        }

        foreach (var child in g.Children)
            Collect(child, at, area, line, points, ref hasArea, ref hasLine);
    }

    private static bool Figure(StreamGeometryContext context, IReadOnlyList<GeoPoint> path, bool closed, Func<GeoPoint, Point> at)
    {
        if (path.Count < (closed ? 3 : 2))
            return false;
        context.BeginFigure(at(path[0]), closed);
        for (var i = 1; i < path.Count; i++)
            context.LineTo(at(path[i]));
        context.EndFigure(closed);
        return true;
    }

    private static (double X, double Y) Origin(GeometryPreviewViewModel model) =>
        ((model.ProjectedBounds.MinX + model.ProjectedBounds.MaxX) / 2, (model.ProjectedBounds.MinY + model.ProjectedBounds.MaxY) / 2);

    // Pixels per projected unit at zoom 1: the data fits the canvas.
    private double BaseScale(GeometryPreviewViewModel model)
    {
        var b = model.ProjectedBounds;
        var w = Math.Max(1, Bounds.Width - (2 * Pad));
        var h = Math.Max(1, Bounds.Height - (2 * Pad));
        var sx = b.Width > 1e-12 ? w / b.Width : double.MaxValue;
        var sy = b.Height > 1e-12 ? h / b.Height : double.MaxValue;
        var s = Math.Min(sx, sy);
        return s == double.MaxValue ? 1 : s;
    }

    private double PixelsPerUnit(GeometryPreviewViewModel model) => BaseScale(model) * model.Zoom;

    private Point ToScreen(GeometryPreviewViewModel model, double x, double y, double scale) =>
        new((Bounds.Width / 2) + ((x - model.CenterX) * scale), (Bounds.Height / 2) - ((y - model.CenterY) * scale));

    /// <inheritdoc />
    public override void Render(DrawingContext context)
    {
        var p = _palette ??= ResolvePalette();
        context.FillRectangle(p.BackgroundBrush, new Rect(Bounds.Size));
        if (_model is not { Status: GeometryStatus.Ready } model)
            return;
        var shapes = _shapes ??= BuildShapes(model);
        var scale = PixelsPerUnit(model);
        var (originX, originY) = Origin(model);
        var screenOrigin = ToScreen(model, originX, originY, scale);

        var hair = 1 / scale;
        using (context.PushTransform(Matrix.CreateScale(scale, -scale) * Matrix.CreateTranslation(screenOrigin.X, screenOrigin.Y)))
        {
            foreach (var shape in shapes)
            {
                var selected = ReferenceEquals(shape.Feature, model.SelectedFeature);
                var color = selected ? p.Warning : p.Accent;
                if (shape.Area is { } area)
                    context.DrawGeometry(new SolidColorBrush(color, selected ? 0.43 : 0.22), new Pen(new SolidColorBrush(color), (selected ? 2.5 : 1.25) * hair), area);
                if (shape.Line is { } line)
                    context.DrawGeometry(null, new Pen(new SolidColorBrush(color), (selected ? 3 : 1.5) * hair, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), line);
            }
        }

        foreach (var shape in shapes)
        {
            var selected = ReferenceEquals(shape.Feature, model.SelectedFeature);
            var radius = selected ? PointRadius + 1.5 : PointRadius;
            foreach (var point in shape.Points)
            {
                var screen = new Point(screenOrigin.X + (point.X * scale), screenOrigin.Y - (point.Y * scale));
                context.DrawEllipse(new SolidColorBrush(selected ? p.Warning : p.Accent), new Pen(p.BackgroundBrush, 1), screen, radius, radius);
            }
        }

        if (model.Projection == GeoProjection.WebMercator)
            DrawScaleBar(context, model, scale, p);
    }

    private void DrawScaleBar(DrawingContext context, GeometryPreviewViewModel model, double scale, Palette p)
    {
        var latitude = Math.Atan(Math.Sinh(model.CenterY * Math.PI / 180));
        var metersPerPixel = MetersPerDegree * Math.Cos(latitude) / scale;
        if (!(metersPerPixel > 0) || double.IsInfinity(metersPerPixel))
            return;
        var target = metersPerPixel * 100;
        var magnitude = Math.Pow(10, Math.Floor(Math.Log10(target)));
        var nice = magnitude * (target / magnitude >= 5 ? 5 : target / magnitude >= 2 ? 2 : 1);
        var length = nice / metersPerPixel;
        const double X = 12;
        var y = Bounds.Height - 14;
        var pen = new Pen(p.Fg2Brush, 2);
        context.DrawLine(pen, new Point(X, y), new Point(X + length, y));
        context.DrawLine(pen, new Point(X, y - 4), new Point(X, y + 4));
        context.DrawLine(pen, new Point(X + length, y - 4), new Point(X + length, y + 4));
        var label = nice >= 1000 ? (nice / 1000).ToString("0.###", CultureInfo.InvariantCulture) + " km" : nice.ToString("0.###", CultureInfo.InvariantCulture) + " m";
        context.DrawText(new FormattedText(label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face, 11, p.Fg2Brush), new Point(X, y - 22));
    }

    private Shape? HitTest(Point screen)
    {
        if (_model is not { Status: GeometryStatus.Ready } model || _shapes is not { } shapes)
            return null;
        var scale = PixelsPerUnit(model);
        var (originX, originY) = Origin(model);
        var origin = ToScreen(model, originX, originY, scale);
        var world = new Point((screen.X - origin.X) / scale, (origin.Y - screen.Y) / scale);
        var slop = HitSlop / scale;
        for (var i = shapes.Count - 1; i >= 0; i--)
        {
            foreach (var point in shapes[i].Points)
            {
                if (Math.Abs(point.X - world.X) <= slop && Math.Abs(point.Y - world.Y) <= slop)
                    return shapes[i];
            }
        }

        var pen = new Pen(Brushes.Black, 2 * slop);
        for (var i = shapes.Count - 1; i >= 0; i--)
        {
            if (shapes[i].Line is { } line && line.StrokeContains(pen, world))
                return shapes[i];
        }

        for (var i = shapes.Count - 1; i >= 0; i--)
        {
            if (shapes[i].Area is { } area && area.FillContains(world))
                return shapes[i];
        }

        return null;
    }

    /// <inheritdoc />
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var properties = e.GetCurrentPoint(this).Properties;
        _pressed = _last = e.GetPosition(this);
        _moved = false;
        _panning = properties.IsLeftButtonPressed || properties.IsMiddleButtonPressed;
        if (_panning)
            e.Pointer.Capture(this);
    }

    /// <inheritdoc />
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_panning || _model is not { Status: GeometryStatus.Ready } model)
            return;
        var now = e.GetPosition(this);
        if (!_moved && Math.Abs(now.X - _pressed.X) + Math.Abs(now.Y - _pressed.Y) < DragThreshold)
            return;
        _moved = true;
        var scale = PixelsPerUnit(model);
        model.Pan(-(now.X - _last.X) / scale, (now.Y - _last.Y) / scale);
        _last = now;
    }

    /// <inheritdoc />
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!_panning)
            return;
        _panning = false;
        e.Pointer.Capture(null);
        if (!_moved && _model is { } model)
            model.SelectedFeature = HitTest(e.GetPosition(this))?.Feature;
    }

    /// <inheritdoc />
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (_model is not { Status: GeometryStatus.Ready } model || e.Delta.Y == 0)
            return;
        // The point under the pointer stays under it.
        var at = e.GetPosition(this);
        var before = PixelsPerUnit(model);
        var anchorX = model.CenterX + ((at.X - (Bounds.Width / 2)) / before);
        var anchorY = model.CenterY - ((at.Y - (Bounds.Height / 2)) / before);
        model.ZoomBy(Math.Pow(1.25, Math.Sign(e.Delta.Y)));
        var after = PixelsPerUnit(model);
        model.Pan(anchorX - ((at.X - (Bounds.Width / 2)) / after) - model.CenterX, anchorY + ((at.Y - (Bounds.Height / 2)) / after) - model.CenterY);
        e.Handled = true;
    }

    private Palette ResolvePalette()
    {
        Color Get(string name) => this.TryFindResource(name, ActualThemeVariant, out var value) && value is ISolidColorBrush b ? b.Color : Colors.Gray;
        return new Palette(Get("SquillBgBaseBrush"), Get("SquillFg2Brush"), Get("SquillAccentBrush"), Get("SquillWarningBrush"));
    }

    private sealed record Shape(GeoFeature Feature, StreamGeometry? Area, StreamGeometry? Line, Point[] Points);

    private sealed class Palette(Color background, Color fg2, Color accent, Color warning)
    {
        public Color Accent { get; } = accent;

        public Color Warning { get; } = warning;

        public IBrush BackgroundBrush { get; } = new SolidColorBrush(background);

        public IBrush Fg2Brush { get; } = new SolidColorBrush(fg2);
    }
}
