namespace Squill.Presentation.Results;

/// <summary>The kind of a <see cref="GeoGeometry"/>.</summary>
public enum GeoKind
{
    /// <summary>One point.</summary>
    Point,

    /// <summary>Several points.</summary>
    MultiPoint,

    /// <summary>One line.</summary>
    LineString,

    /// <summary>Several lines.</summary>
    MultiLineString,

    /// <summary>One polygon, with holes.</summary>
    Polygon,

    /// <summary>Several polygons.</summary>
    MultiPolygon,

    /// <summary>Several geometries of any kind.</summary>
    GeometryCollection,
}

/// <summary>A position; extra dimensions (Z, M) are dropped.</summary>
/// <param name="X">The first coordinate (longitude for geographic data).</param>
/// <param name="Y">The second coordinate (latitude for geographic data).</param>
public readonly record struct GeoPoint(double X, double Y);

/// <summary>A polygon: the outer ring first, then the holes; each ring lists its points, closed or not.</summary>
/// <param name="Rings">The rings.</param>
public sealed record GeoPolygon(IReadOnlyList<IReadOnlyList<GeoPoint>> Rings);

/// <summary>A shape. Only the parts of its kind are filled: <see cref="Points"/>, <see cref="Lines"/>, <see cref="Polygons"/> or <see cref="Children"/>.</summary>
/// <param name="Kind">The kind.</param>
/// <param name="Points">The points of a point or multi-point.</param>
/// <param name="Lines">The lines of a line or multi-line.</param>
/// <param name="Polygons">The polygons of a polygon or multi-polygon.</param>
/// <param name="Children">The members of a collection.</param>
public sealed record GeoGeometry(
    GeoKind Kind,
    IReadOnlyList<GeoPoint> Points,
    IReadOnlyList<IReadOnlyList<GeoPoint>> Lines,
    IReadOnlyList<GeoPolygon> Polygons,
    IReadOnlyList<GeoGeometry> Children)
{
    /// <summary>Gets the number of points in the shape, including those of its members.</summary>
    public int VertexCount =>
        Points.Count + Lines.Sum(l => l.Count) + Polygons.Sum(p => p.Rings.Sum(r => r.Count)) + Children.Sum(c => c.VertexCount);

    /// <summary>Calls <paramref name="visit"/> for every point of the shape, members included.</summary>
    /// <param name="visit">The callback.</param>
    public void ForEachPoint(Action<GeoPoint> visit)
    {
        ArgumentNullException.ThrowIfNull(visit);
        foreach (var p in Points)
            visit(p);
        foreach (var l in Lines)
            foreach (var p in l)
                visit(p);
        foreach (var polygon in Polygons)
            foreach (var ring in polygon.Rings)
                foreach (var p in ring)
                    visit(p);
        foreach (var c in Children)
            c.ForEachPoint(visit);
    }

    /// <summary>Keeps every <paramref name="stride"/>th point of each line and ring (and always the last), and every <paramref name="stride"/>th point of a point set.</summary>
    /// <param name="stride">The step, at least 1.</param>
    /// <returns>The thinner shape, or this one when <paramref name="stride"/> is 1.</returns>
    public GeoGeometry Simplify(int stride) => stride <= 1 ? this : this with
    {
        Points = [.. Points.Where((_, i) => i % stride == 0)],
        Lines = [.. Lines.Select(l => Thin(l, stride))],
        Polygons = [.. Polygons.Select(p => new GeoPolygon([.. p.Rings.Select(r => Thin(r, stride))]))],
        Children = [.. Children.Select(c => c.Simplify(stride))],
    };

    private static IReadOnlyList<GeoPoint> Thin(IReadOnlyList<GeoPoint> path, int stride)
    {
        if (path.Count <= 2)
            return path;
        var kept = new List<GeoPoint>();
        for (var i = 0; i < path.Count; i += stride)
            kept.Add(path[i]);
        if (kept[^1] != path[^1])
            kept.Add(path[^1]);
        return kept;
    }
}

/// <summary>One drawn item: a geometry with its properties.</summary>
/// <param name="Id">The GeoJSON id, or the position (or result row number) of the item.</param>
/// <param name="Geometry">The shape; an empty collection when the source had none.</param>
/// <param name="Properties">The GeoJSON properties as text, in source order; empty for a bare geometry.</param>
public sealed record GeoFeature(string Id, GeoGeometry Geometry, IReadOnlyList<KeyValuePair<string, string>> Properties);

/// <summary>A rectangle in the coordinates of the data.</summary>
/// <param name="MinX">The left edge.</param>
/// <param name="MinY">The bottom edge.</param>
/// <param name="MaxX">The right edge.</param>
/// <param name="MaxY">The top edge.</param>
public readonly record struct GeoBounds(double MinX, double MinY, double MaxX, double MaxY)
{
    /// <summary>Gets the width.</summary>
    public double Width => MaxX - MinX;

    /// <summary>Gets the height.</summary>
    public double Height => MaxY - MinY;
}
