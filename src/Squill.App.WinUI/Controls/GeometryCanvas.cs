using System.ComponentModel;
using System.Globalization;
using System.Numerics;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Geometry;
using Microsoft.Graphics.Canvas.Text;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Squill.Presentation.Results;
using Windows.UI;

namespace Squill.App.WinUI.Controls;

/// <summary>
/// Custom-drawn shapes of a <see cref="GeometryPreviewViewModel"/> on Win2D: filled polygons, outlines, lines, points and a scale bar for
/// <see cref="GeoProjection.WebMercator"/>. The model owns zoom and centre; the canvas turns wheel, drag and click into model calls.
/// </summary>
public sealed partial class GeometryCanvas : Grid
{
    private const float Pad = 16;
    private const double DragThreshold = 3;
    private const float PointRadius = 3.5f;
    private const float HitSlop = 6;
    private const double MetersPerDegree = 111_319.49;

    private readonly CanvasControl _canvas = new();
    private GeometryPreviewViewModel? _model;
    private List<Shape>? _shapes;
    private Palette? _palette;
    private Vector2 _pressed;
    private Vector2 _last;
    private bool _panning;
    private bool _moved;

    /// <summary>Creates the canvas.</summary>
    public GeometryCanvas()
    {
        Children.Add(_canvas);
        _canvas.Draw += OnDraw;
        _canvas.CreateResources += (_, _) => ReleaseShapes();
        _canvas.PointerPressed += OnPointerPressed;
        _canvas.PointerMoved += OnPointerMoved;
        _canvas.PointerReleased += OnPointerReleased;
        _canvas.PointerCanceled += OnPointerReleased;
        _canvas.PointerWheelChanged += OnPointerWheelChanged;
        _canvas.ActualThemeChanged += (_, _) =>
        {
            _palette = null;
            _canvas.Invalidate();
        };
        _canvas.Unloaded += (_, _) =>
        {
            ReleaseShapes();
            _canvas.RemoveFromVisualTree();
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
            ReleaseShapes();
            _canvas.Invalidate();
        }
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e) => _canvas.Invalidate();

    private void ReleaseShapes()
    {
        if (_shapes is null)
            return;
        foreach (var shape in _shapes)
        {
            shape.Area?.Dispose();
            shape.Line?.Dispose();
        }

        _shapes = null;
    }

    // The geometry is built once per model, relative to the middle of the data (float precision), and drawn under a transform: zoom never rebuilds it.
    private List<Shape> BuildShapes(ICanvasResourceCreator device, GeometryPreviewViewModel model)
    {
        var originX = (model.ProjectedBounds.MinX + model.ProjectedBounds.MaxX) / 2;
        var originY = (model.ProjectedBounds.MinY + model.ProjectedBounds.MaxY) / 2;
        Vector2 At(GeoPoint p)
        {
            var q = model.Project(p);
            return new Vector2((float)(q.X - originX), (float)(q.Y - originY));
        }

        var shapes = new List<Shape>();
        foreach (var feature in model.DrawnFeatures)
        {
            var rings = new List<Vector2[]>();
            var lines = new List<Vector2[]>();
            var points = new List<Vector2>();
            Collect(feature.Geometry, At, rings, lines, points);
            shapes.Add(new Shape(feature, Path(device, rings, true), Path(device, lines, false), [.. points]));
        }

        return shapes;
    }

    private static void Collect(GeoGeometry g, Func<GeoPoint, Vector2> at, List<Vector2[]> rings, List<Vector2[]> lines, List<Vector2> points)
    {
        points.AddRange(g.Points.Select(at));
        lines.AddRange(g.Lines.Select(l => l.Select(at).ToArray()));
        foreach (var polygon in g.Polygons)
            rings.AddRange(polygon.Rings.Select(r => r.Select(at).ToArray()));
        foreach (var child in g.Children)
            Collect(child, at, rings, lines, points);
    }

    private static CanvasGeometry? Path(ICanvasResourceCreator device, List<Vector2[]> paths, bool closed)
    {
        var usable = paths.Where(p => p.Length >= (closed ? 3 : 2)).ToList();
        if (usable.Count == 0)
            return null;
        using var builder = new CanvasPathBuilder(device);
        // Alternate fill leaves a hole where a ring lies inside another.
        builder.SetFilledRegionDetermination(CanvasFilledRegionDetermination.Alternate);
        foreach (var path in usable)
        {
            builder.BeginFigure(path[0]);
            for (var i = 1; i < path.Length; i++)
                builder.AddLine(path[i]);
            builder.EndFigure(closed ? CanvasFigureLoop.Closed : CanvasFigureLoop.Open);
        }

        return CanvasGeometry.CreatePath(builder);
    }

    // Pixels per projected unit at zoom 1: the data fits the canvas.
    private float BaseScale(GeometryPreviewViewModel model)
    {
        var b = model.ProjectedBounds;
        var w = Math.Max(1, (float)_canvas.ActualWidth - (2 * Pad));
        var h = Math.Max(1, (float)_canvas.ActualHeight - (2 * Pad));
        var sx = b.Width > 1e-12 ? w / b.Width : double.MaxValue;
        var sy = b.Height > 1e-12 ? h / b.Height : double.MaxValue;
        var s = Math.Min(sx, sy);
        return s == double.MaxValue ? 1 : (float)s;
    }

    private float PixelsPerUnit(GeometryPreviewViewModel model) => (float)(BaseScale(model) * model.Zoom);

    private Vector2 ToScreen(GeometryPreviewViewModel model, double x, double y, float scale) =>
        new((float)((_canvas.ActualWidth / 2) + ((x - model.CenterX) * scale)), (float)((_canvas.ActualHeight / 2) - ((y - model.CenterY) * scale)));

    private void OnDraw(CanvasControl sender, CanvasDrawEventArgs args)
    {
        var ds = args.DrawingSession;
        var p = _palette ??= ResolvePalette();
        ds.Clear(p.Background);
        if (_model is not { Status: GeometryStatus.Ready } model)
            return;
        var shapes = _shapes ??= BuildShapes(sender, model);
        var scale = PixelsPerUnit(model);
        var originX = (model.ProjectedBounds.MinX + model.ProjectedBounds.MaxX) / 2;
        var originY = (model.ProjectedBounds.MinY + model.ProjectedBounds.MaxY) / 2;
        var screenOrigin = ToScreen(model, originX, originY, scale);
        ds.Transform = Matrix3x2.CreateScale(scale, -scale) * Matrix3x2.CreateTranslation(screenOrigin);

        var hair = 1f / scale;
        foreach (var shape in shapes)
        {
            var selected = ReferenceEquals(shape.Feature, model.SelectedFeature);
            var fill = selected ? p.Warning : p.Accent;
            if (shape.Area is { } area)
            {
                var translucent = fill;
                translucent.A = (byte)(selected ? 110 : 56);
                ds.FillGeometry(area, translucent);
                ds.DrawGeometry(area, fill, (selected ? 2.5f : 1.25f) * hair);
            }

            if (shape.Line is { } line)
                ds.DrawGeometry(line, fill, (selected ? 3f : 1.5f) * hair, new CanvasStrokeStyle { StartCap = CanvasCapStyle.Round, EndCap = CanvasCapStyle.Round, LineJoin = CanvasLineJoin.Round });
        }

        ds.Transform = Matrix3x2.Identity;
        foreach (var shape in shapes)
        {
            var selected = ReferenceEquals(shape.Feature, model.SelectedFeature);
            foreach (var point in shape.Points)
            {
                var screen = screenOrigin + new Vector2(point.X * scale, -point.Y * scale);
                ds.FillCircle(screen, selected ? PointRadius + 1.5f : PointRadius, selected ? p.Warning : p.Accent);
                ds.DrawCircle(screen, selected ? PointRadius + 1.5f : PointRadius, p.Background, 1);
            }
        }

        if (model.Projection == GeoProjection.WebMercator)
            DrawScaleBar(ds, model, scale, p);
    }

    private void DrawScaleBar(CanvasDrawingSession ds, GeometryPreviewViewModel model, float scale, Palette p)
    {
        var latitude = Math.Atan(Math.Sinh(model.CenterY * Math.PI / 180));
        var metersPerPixel = MetersPerDegree * Math.Cos(latitude) / scale;
        if (!(metersPerPixel > 0) || double.IsInfinity(metersPerPixel))
            return;
        var target = metersPerPixel * 100;
        var magnitude = Math.Pow(10, Math.Floor(Math.Log10(target)));
        var nice = magnitude * (target / magnitude >= 5 ? 5 : target / magnitude >= 2 ? 2 : 1);
        var length = (float)(nice / metersPerPixel);
        var x = 12f;
        var y = (float)_canvas.ActualHeight - 14;
        ds.DrawLine(x, y, x + length, y, p.Fg2, 2);
        ds.DrawLine(x, y - 4, x, y + 4, p.Fg2, 2);
        ds.DrawLine(x + length, y - 4, x + length, y + 4, p.Fg2, 2);
        var label = nice >= 1000 ? (nice / 1000).ToString("0.###", CultureInfo.InvariantCulture) + " km" : nice.ToString("0.###", CultureInfo.InvariantCulture) + " m";
        using var format = new CanvasTextFormat { FontSize = 11 };
        ds.DrawText(label, x, y - 20, p.Fg2, format);
    }

    private Shape? HitTest(Vector2 screen)
    {
        if (_model is not { Status: GeometryStatus.Ready } model || _shapes is not { } shapes)
            return null;
        var scale = PixelsPerUnit(model);
        var originX = (model.ProjectedBounds.MinX + model.ProjectedBounds.MaxX) / 2;
        var originY = (model.ProjectedBounds.MinY + model.ProjectedBounds.MaxY) / 2;
        var origin = ToScreen(model, originX, originY, scale);
        var world = new Vector2((screen.X - origin.X) / scale, (origin.Y - screen.Y) / scale);
        var slop = HitSlop / scale;
        for (var i = shapes.Count - 1; i >= 0; i--)
        {
            foreach (var point in shapes[i].Points)
                if (Vector2.Distance(point, world) <= slop)
                    return shapes[i];
        }

        for (var i = shapes.Count - 1; i >= 0; i--)
        {
            if (shapes[i].Line is { } line && line.StrokeContainsPoint(world, 2 * slop))
                return shapes[i];
        }

        for (var i = shapes.Count - 1; i >= 0; i--)
        {
            if (shapes[i].Area is { } area && area.FillContainsPoint(world))
                return shapes[i];
        }

        return null;
    }

    private Vector2 Position(PointerRoutedEventArgs e)
    {
        var point = e.GetCurrentPoint(_canvas).Position;
        return new Vector2((float)point.X, (float)point.Y);
    }

    private void OnPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        _pressed = _last = Position(e);
        _moved = false;
        _panning = e.GetCurrentPoint(_canvas).Properties.IsLeftButtonPressed || e.GetCurrentPoint(_canvas).Properties.IsMiddleButtonPressed;
        if (_panning)
            _canvas.CapturePointer(e.Pointer);
    }

    private void OnPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (!_panning || _model is not { Status: GeometryStatus.Ready } model)
            return;
        var now = Position(e);
        if (!_moved && Vector2.Distance(now, _pressed) < DragThreshold)
            return;
        _moved = true;
        var scale = PixelsPerUnit(model);
        model.Pan(-(now.X - _last.X) / scale, (now.Y - _last.Y) / scale);
        _last = now;
    }

    private void OnPointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (!_panning)
            return;
        _panning = false;
        _canvas.ReleasePointerCapture(e.Pointer);
        if (!_moved && _model is { } model)
            model.SelectedFeature = HitTest(Position(e))?.Feature;
    }

    // The point under the pointer stays under it.
    private void OnPointerWheelChanged(object sender, PointerRoutedEventArgs e)
    {
        var point = e.GetCurrentPoint(_canvas);
        if (_model is not { Status: GeometryStatus.Ready } model || point.Properties.MouseWheelDelta == 0)
            return;
        var before = PixelsPerUnit(model);
        var dx = (point.Position.X - (_canvas.ActualWidth / 2)) / before;
        var dy = (point.Position.Y - (_canvas.ActualHeight / 2)) / before;
        var anchorX = model.CenterX + dx;
        var anchorY = model.CenterY - dy;
        model.ZoomBy(Math.Pow(1.25, Math.Sign(point.Properties.MouseWheelDelta)));
        var after = PixelsPerUnit(model);
        model.Pan(anchorX - ((point.Position.X - (_canvas.ActualWidth / 2)) / after) - model.CenterX, anchorY + ((point.Position.Y - (_canvas.ActualHeight / 2)) / after) - model.CenterY);
        e.Handled = true;
    }

    private Palette ResolvePalette()
    {
        var key = _canvas.ActualTheme == ElementTheme.Light ? "Light" : "Default";
        var theme = DataGridCanvas.FindThemeDictionary(Application.Current.Resources, key)!;
        Color Get(string name) => (Color)theme[name];
        return new Palette(Get("SquillBgBaseColor"), Get("SquillFg2Color"), Get("SquillAccentColor"), Get("SquillWarningColor"));
    }

    private sealed record Shape(GeoFeature Feature, CanvasGeometry? Area, CanvasGeometry? Line, Vector2[] Points);

    private sealed record Palette(Color Background, Color Fg2, Color Accent, Color Warning);
}
