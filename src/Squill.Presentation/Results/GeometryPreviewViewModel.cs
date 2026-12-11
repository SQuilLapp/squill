using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Squill.Presentation.Localization;

namespace Squill.Presentation.Results;

/// <summary>Whether a <see cref="GeometryPreviewViewModel"/> has shapes to draw.</summary>
public enum GeometryStatus
{
    /// <summary>There are shapes.</summary>
    Ready,

    /// <summary>No value could be read.</summary>
    Invalid,

    /// <summary>The values were read but hold no point.</summary>
    Empty,
}

/// <summary>How data coordinates are laid on the canvas.</summary>
public enum GeoProjection
{
    /// <summary>x and y are used as they are (unknown coordinate system).</summary>
    Planar,

    /// <summary>The data looks like longitude and latitude, drawn with the Web Mercator shape (no map tiles).</summary>
    WebMercator,
}

/// <summary>
/// Shapes read from GeoJSON or WKT values, with their bounds, projection, pan and zoom, and the selected item, for a canvas
/// head to draw. Nothing here touches the network: there is no basemap.
/// </summary>
public sealed partial class GeometryPreviewViewModel : ViewModelBase
{
    /// <summary>The most vertices drawn; above it the shapes are thinned by a stride.</summary>
    public const int MaxVertices = 100_000;

    /// <summary>The smallest zoom, 1 being the whole data in view.</summary>
    public const double MinZoom = 0.1;

    /// <summary>The largest zoom.</summary>
    public const double MaxZoom = 10_000_000;

    private const double MaxMercatorLatitude = 85.0511287798;

    private GeometryPreviewViewModel(GeometryStatus status, string? message, IReadOnlyList<GeoFeature> features, int maxVertices)
    {
        Status = status;
        Message = message;
        Features = features;
        if (status != GeometryStatus.Ready)
        {
            DrawnFeatures = features;
            return;
        }

        VertexCount = features.Sum(f => f.Geometry.VertexCount);
        var stride = VertexCount > maxVertices ? (int)Math.Ceiling(VertexCount / (double)maxVertices) : 1;
        DrawnFeatures = stride == 1 ? features : [.. features.Select(f => f with { Geometry = f.Geometry.Simplify(stride) })];
        DrawnVertexCount = DrawnFeatures.Sum(f => f.Geometry.VertexCount);
        if (stride > 1)
            Notice = UiText.Format("geometry.simplified", DrawnVertexCount, VertexCount);
        var bounds = BoundsOf(features, null);
        Bounds = bounds!.Value;
        Projection = Bounds is { MinX: >= -180, MaxX: <= 180, MinY: >= -90, MaxY: <= 90 } ? GeoProjection.WebMercator : GeoProjection.Planar;
        var projected = BoundsOf(features, Project)!.Value;
        ProjectedBounds = projected;
        CenterX = (projected.MinX + projected.MaxX) / 2;
        CenterY = (projected.MinY + projected.MaxY) / 2;
    }

    /// <summary>Gets whether there are shapes to draw.</summary>
    public GeometryStatus Status { get; }

    /// <summary>Gets why nothing can be drawn, or the number of unreadable values; <see langword="null"/> otherwise.</summary>
    public string? Message { get; }

    /// <summary>Gets every item read.</summary>
    public IReadOnlyList<GeoFeature> Features { get; }

    /// <summary>Gets the items to draw: <see cref="Features"/>, thinned when they hold more than <see cref="MaxVertices"/> points.</summary>
    public IReadOnlyList<GeoFeature> DrawnFeatures { get; }

    /// <summary>Gets the number of points in <see cref="Features"/>.</summary>
    public int VertexCount { get; }

    /// <summary>Gets the number of points in <see cref="DrawnFeatures"/>.</summary>
    public int DrawnVertexCount { get; }

    /// <summary>Gets the sentence that says the shapes were thinned, or <see langword="null"/>.</summary>
    public string? Notice { get; }

    /// <summary>Gets the bounds of the data, in its own coordinates; the default value when <see cref="Status"/> is not <see cref="GeometryStatus.Ready"/>.</summary>
    public GeoBounds Bounds { get; }

    /// <summary>Gets how the data is laid on the canvas.</summary>
    public GeoProjection Projection { get; }

    /// <summary>Gets the bounds after <see cref="Project"/>: what the canvas fits at zoom 1.</summary>
    public GeoBounds ProjectedBounds { get; }

    /// <summary>Gets the tip shown for a column the driver cannot read as a geometry.</summary>
    public static string PostgisHint => UiText.Get("geometry.postgisHint");

    /// <summary>Gets the zoom, 1 being <see cref="ProjectedBounds"/> in view.</summary>
    [ObservableProperty]
    public partial double Zoom { get; private set; } = 1;

    /// <summary>Gets the x of the point at the middle of the canvas, projected.</summary>
    [ObservableProperty]
    public partial double CenterX { get; private set; }

    /// <summary>Gets the y of the point at the middle of the canvas, projected.</summary>
    [ObservableProperty]
    public partial double CenterY { get; private set; }

    /// <summary>Gets or sets the clicked item, or <see langword="null"/>.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedProperties))]
    public partial GeoFeature? SelectedFeature { get; set; }

    /// <summary>Gets the properties of <see cref="SelectedFeature"/>; empty without a selection.</summary>
    public IReadOnlyList<KeyValuePair<string, string>> SelectedProperties => SelectedFeature?.Properties ?? [];

    /// <summary>Reads values off the calling thread.</summary>
    /// <param name="sources">The values with the id of each: a result row number, or any label.</param>
    /// <param name="maxVertices">The most vertices drawn.</param>
    /// <returns>
    /// The preview. An item that holds several features (a FeatureCollection) gets <c>id.featureId</c> as id, unless it is the only source.
    /// A value that cannot be read is skipped and counted in <see cref="Message"/>; <see cref="Status"/> is <see cref="GeometryStatus.Invalid"/> when none can.
    /// </returns>
    public static Task<GeometryPreviewViewModel> CreateAsync(IReadOnlyList<KeyValuePair<string, string>> sources, int maxVertices = MaxVertices)
    {
        ArgumentNullException.ThrowIfNull(sources);
        return Task.Run(() => Create(sources, maxVertices));
    }

    private static GeometryPreviewViewModel Create(IReadOnlyList<KeyValuePair<string, string>> sources, int maxVertices)
    {
        var features = new List<GeoFeature>();
        var skipped = 0;
        string? firstError = null;
        foreach (var (id, text) in sources)
        {
            if (!GeometryParser.TryParse(text, out var read, out var error))
            {
                skipped++;
                firstError ??= error;
                continue;
            }

            features.AddRange(sources.Count == 1 ? read : read.Select(f => f with { Id = read.Count == 1 ? id : $"{id}.{f.Id}" }));
        }

        if (features.Count == 0 && skipped > 0)
            return new GeometryPreviewViewModel(GeometryStatus.Invalid, firstError, [], maxVertices);
        if (features.Sum(f => f.Geometry.VertexCount) == 0)
            return new GeometryPreviewViewModel(GeometryStatus.Empty, UiText.Get("geometry.empty"), features, maxVertices);
        return new GeometryPreviewViewModel(GeometryStatus.Ready, skipped > 0 ? UiText.Format("geometry.skipped", skipped) : null, features, maxVertices);
    }

    /// <summary>Lays a data point on the canvas plane (y up).</summary>
    /// <param name="point">The point in data coordinates.</param>
    /// <returns>The point itself for <see cref="GeoProjection.Planar"/>; for <see cref="GeoProjection.WebMercator"/> the longitude and the Mercator y, both in degrees.</returns>
    public GeoPoint Project(GeoPoint point)
    {
        if (Projection == GeoProjection.Planar)
            return point;
        var lat = Math.Clamp(point.Y, -MaxMercatorLatitude, MaxMercatorLatitude) * Math.PI / 180;
        return new GeoPoint(point.X, Math.Log(Math.Tan(Math.PI / 4 + lat / 2)) * 180 / Math.PI);
    }

    /// <summary>Multiplies the zoom, within <see cref="MinZoom"/> and <see cref="MaxZoom"/>.</summary>
    /// <param name="factor">More than 1 zooms in.</param>
    public void ZoomBy(double factor) => Zoom = Math.Clamp(Zoom * factor, MinZoom, MaxZoom);

    /// <summary>Moves the middle of the canvas.</summary>
    /// <param name="dx">The shift in projected units, positive to the right.</param>
    /// <param name="dy">The shift in projected units, positive up.</param>
    public void Pan(double dx, double dy)
    {
        CenterX += dx;
        CenterY += dy;
    }

    /// <summary>Shows the whole data again.</summary>
    [RelayCommand]
    private void ResetView()
    {
        Zoom = 1;
        CenterX = (ProjectedBounds.MinX + ProjectedBounds.MaxX) / 2;
        CenterY = (ProjectedBounds.MinY + ProjectedBounds.MaxY) / 2;
    }

    [RelayCommand]
    private void ZoomIn() => ZoomBy(2);

    [RelayCommand]
    private void ZoomOut() => ZoomBy(0.5);

    private static GeoBounds? BoundsOf(IReadOnlyList<GeoFeature> features, Func<GeoPoint, GeoPoint>? map)
    {
        double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
        var any = false;
        foreach (var f in features)
        {
            f.Geometry.ForEachPoint(p =>
            {
                var q = map is null ? p : map(p);
                minX = Math.Min(minX, q.X);
                minY = Math.Min(minY, q.Y);
                maxX = Math.Max(maxX, q.X);
                maxY = Math.Max(maxY, q.Y);
                any = true;
            });
        }

        return any ? new GeoBounds(minX, minY, maxX, maxY) : null;
    }
}
