using System.Globalization;
using System.Text.Json;
using Squill.Presentation.Localization;

namespace Squill.Presentation.Results;

/// <summary>Reads GeoJSON and WKT text into <see cref="GeoFeature"/>s. WKB is not read.</summary>
public static class GeometryParser
{
    private static readonly GeoPoint[] NoPoints = [];
    private static readonly IReadOnlyList<GeoPoint>[] NoLines = [];
    private static readonly GeoPolygon[] NoPolygons = [];
    private static readonly GeoGeometry[] NoChildren = [];

    /// <summary>Reads a value: GeoJSON when it starts with <c>{</c>, otherwise WKT (an <c>SRID=n;</c> prefix is skipped).</summary>
    /// <param name="text">The text.</param>
    /// <param name="features">The features: one per Feature or bare geometry, one per member of a FeatureCollection.</param>
    /// <param name="error">Why the text cannot be read.</param>
    /// <returns><see langword="true"/> when the text was read.</returns>
    public static bool TryParse(string text, out IReadOnlyList<GeoFeature> features, out string? error)
    {
        ArgumentNullException.ThrowIfNull(text);
        features = [];
        try
        {
            var trimmed = text.Trim();
            features = trimmed.StartsWith('{') ? FromJson(trimmed) : [new GeoFeature("1", new WktReader(trimmed).ReadAll(), [])];
            error = null;
            return true;
        }
        catch (Exception ex) when (ex is JsonException or FormatException or InvalidOperationException or KeyNotFoundException)
        {
            features = [];
            error = ex.Message;
            return false;
        }
    }

    private static readonly string[] WktKeywords = ["POINT", "LINESTRING", "POLYGON", "MULTIPOINT", "MULTILINESTRING", "MULTIPOLYGON", "GEOMETRYCOLLECTION"];

    /// <summary>Tells, from the start of the text only, whether it may be GeoJSON or WKT, so a head can offer the map without parsing a large value.</summary>
    /// <param name="text">The value.</param>
    /// <returns><see langword="true"/> for a WKT keyword, or JSON that mentions coordinates, features or geometries in its first 64 KB.</returns>
    public static bool LooksLikeGeometry(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return false;
        var span = text.AsSpan().TrimStart();
        if (span[0] == '{')
        {
            var head = span[..Math.Min(span.Length, 65_536)];
            return head.Contains("\"coordinates\"", StringComparison.Ordinal) || head.Contains("\"features\"", StringComparison.Ordinal)
                || head.Contains("\"geometries\"", StringComparison.Ordinal) || head.Contains("\"geometry\"", StringComparison.Ordinal);
        }

        if (span.StartsWith("SRID=", StringComparison.OrdinalIgnoreCase) && span.IndexOf(';') is >= 0 and var semicolon)
            span = span[(semicolon + 1)..].TrimStart();
        foreach (var keyword in WktKeywords)
            if (span.StartsWith(keyword, StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }

    private static FormatException Bad(string key, params object[] args) => new(UiText.Format(key, args));

    private static List<GeoFeature> FromJson(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var type = TypeOf(root);
        if (type == "FeatureCollection")
        {
            var list = new List<GeoFeature>();
            foreach (var f in root.GetProperty("features").EnumerateArray())
                list.Add(ReadFeature(f, (list.Count + 1).ToString(CultureInfo.InvariantCulture)));
            return list;
        }

        return [type == "Feature" ? ReadFeature(root, "1") : new GeoFeature("1", ReadGeometry(root), [])];
    }

    private static string TypeOf(JsonElement e) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty("type", out var t) && t.ValueKind == JsonValueKind.String
            ? t.GetString()!
            : throw Bad("geometry.badGeoJson");

    private static GeoFeature ReadFeature(JsonElement f, string fallbackId)
    {
        if (TypeOf(f) != "Feature")
            throw Bad("geometry.badGeoJson");
        var id = f.TryGetProperty("id", out var i) && i.ValueKind != JsonValueKind.Null ? Text(i) : fallbackId;
        var props = new List<KeyValuePair<string, string>>();
        if (f.TryGetProperty("properties", out var p) && p.ValueKind == JsonValueKind.Object)
            foreach (var member in p.EnumerateObject())
                props.Add(new(member.Name, Text(member.Value)));
        var geometry = f.TryGetProperty("geometry", out var g) && g.ValueKind == JsonValueKind.Object
            ? ReadGeometry(g)
            : new GeoGeometry(GeoKind.GeometryCollection, NoPoints, NoLines, NoPolygons, NoChildren);
        return new GeoFeature(id, geometry, props);
    }

    private static string Text(JsonElement e) => e.ValueKind == JsonValueKind.String ? e.GetString()! : e.GetRawText();

    private static GeoGeometry ReadGeometry(JsonElement g)
    {
        var type = TypeOf(g);
        if (type == "GeometryCollection")
            return new GeoGeometry(GeoKind.GeometryCollection, NoPoints, NoLines, NoPolygons, [.. g.GetProperty("geometries").EnumerateArray().Select(ReadGeometry)]);
        var c = g.GetProperty("coordinates");
        return type switch
        {
            "Point" => Make(GeoKind.Point, points: [Pt(c)]),
            "MultiPoint" => Make(GeoKind.MultiPoint, points: [.. c.EnumerateArray().Select(Pt)]),
            "LineString" => Make(GeoKind.LineString, lines: [Path(c)]),
            "MultiLineString" => Make(GeoKind.MultiLineString, lines: [.. c.EnumerateArray().Select(Path)]),
            "Polygon" => Make(GeoKind.Polygon, polygons: [Poly(c)]),
            "MultiPolygon" => Make(GeoKind.MultiPolygon, polygons: [.. c.EnumerateArray().Select(Poly)]),
            _ => throw Bad("geometry.unknownType", type),
        };
    }

    private static GeoGeometry Make(GeoKind kind, GeoPoint[]? points = null, IReadOnlyList<GeoPoint>[]? lines = null, GeoPolygon[]? polygons = null) =>
        new(kind, points ?? NoPoints, lines ?? NoLines, polygons ?? NoPolygons, NoChildren);

    private static GeoPoint Pt(JsonElement e)
    {
        if (e.ValueKind != JsonValueKind.Array || e.GetArrayLength() < 2)
            throw Bad("geometry.badGeoJson");
        return new GeoPoint(e[0].GetDouble(), e[1].GetDouble());
    }

    private static IReadOnlyList<GeoPoint> Path(JsonElement e) => [.. e.EnumerateArray().Select(Pt)];

    private static GeoPolygon Poly(JsonElement e) => new([.. e.EnumerateArray().Select(Path)]);

    // A small recursive-descent reader for the WKT kinds above.
    private sealed class WktReader(string text)
    {
        private int _pos;

        public GeoGeometry ReadAll()
        {
            if (text.StartsWith("SRID=", StringComparison.OrdinalIgnoreCase))
            {
                var semi = text.IndexOf(';', StringComparison.Ordinal);
                _pos = semi < 0 ? throw Bad("geometry.badWkt", 0) : semi + 1;
            }

            var geometry = ReadGeometry();
            return Peek() == '\0' ? geometry : throw Bad("geometry.badWkt", _pos);
        }

        private GeoGeometry ReadGeometry()
        {
            var word = Word().ToUpperInvariant();
            var next = Word().ToUpperInvariant();
            // Z, M and ZM only say which extra numbers follow; they are dropped.
            var empty = next == "EMPTY";
            if (!empty && next is not ("" or "Z" or "M" or "ZM"))
                throw Bad("geometry.badWkt", _pos);
            if (!empty && Peek() != '(')
                throw Bad("geometry.badWkt", _pos);
            return word switch
            {
                "POINT" => Make(GeoKind.Point, points: empty ? [] : Group(Point)),
                "MULTIPOINT" => Make(GeoKind.MultiPoint, points: empty ? [] : Group(MultiPointItem)),
                "LINESTRING" => Make(GeoKind.LineString, lines: empty ? [] : [Path()]),
                "MULTILINESTRING" => Make(GeoKind.MultiLineString, lines: empty ? [] : [.. List(Path)]),
                "POLYGON" => Make(GeoKind.Polygon, polygons: empty ? [] : [Polygon()]),
                "MULTIPOLYGON" => Make(GeoKind.MultiPolygon, polygons: empty ? [] : [.. List(Polygon)]),
                "GEOMETRYCOLLECTION" => new GeoGeometry(GeoKind.GeometryCollection, NoPoints, NoLines, NoPolygons, empty ? [] : [.. List(ReadGeometry)]),
                _ => throw Bad("geometry.unknownType", word),
            };
        }

        private GeoPoint[] Group(Func<GeoPoint> item) => [.. List(item)];

        private GeoPoint MultiPointItem()
        {
            if (Peek() != '(')
                return Point();
            Expect('(');
            var p = Point();
            Expect(')');
            return p;
        }

        private GeoPoint Point()
        {
            var x = Number();
            var y = Number();
            while (char.IsAsciiDigit(Peek()) || Peek() is '-' or '+' or '.')
                Number();
            return new GeoPoint(x, y);
        }

        private GeoPoint[] Path() => Group(Point);

        private GeoPolygon Polygon() => new([.. List(Path)]);

        private List<T> List<T>(Func<T> item)
        {
            Expect('(');
            var list = new List<T> { item() };
            while (Accept(','))
                list.Add(item());
            Expect(')');
            return list;
        }

        private double Number()
        {
            Skip();
            var start = _pos;
            while (_pos < text.Length && (char.IsAsciiDigit(text[_pos]) || text[_pos] is '-' or '+' or '.' or 'e' or 'E'))
                _pos++;
            return double.TryParse(text.AsSpan(start, _pos - start), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v)
                ? v
                : throw Bad("geometry.badWkt", start);
        }

        private string Word()
        {
            Skip();
            var start = _pos;
            while (_pos < text.Length && char.IsAsciiLetter(text[_pos]))
                _pos++;
            return text[start.._pos];
        }

        private char Peek()
        {
            Skip();
            return _pos < text.Length ? text[_pos] : '\0';
        }

        private void Skip()
        {
            while (_pos < text.Length && char.IsWhiteSpace(text[_pos]))
                _pos++;
        }

        private bool Accept(char c)
        {
            if (Peek() != c)
                return false;
            _pos++;
            return true;
        }

        private void Expect(char c)
        {
            if (!Accept(c))
                throw Bad("geometry.badWkt", _pos);
        }
    }
}
