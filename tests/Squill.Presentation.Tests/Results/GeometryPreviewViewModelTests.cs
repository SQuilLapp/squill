using Squill.Presentation.Results;
using Xunit;

namespace Squill.Presentation.Tests.Results;

public sealed class GeometryPreviewViewModelTests
{
    private static IReadOnlyList<GeoFeature> Parse(string text)
    {
        Assert.True(GeometryParser.TryParse(text, out var features, out var error), error);
        return features;
    }

    private static GeoGeometry One(string text) => Assert.Single(Parse(text)).Geometry;

    private static string Coords(string type, string coordinates) => "{\"type\":\"" + type + "\",\"coordinates\":" + coordinates + "}";

    [Theory]
    [InlineData("Point", "[1,2]", GeoKind.Point, 1)]
    [InlineData("MultiPoint", "[[1,2],[3,4]]", GeoKind.MultiPoint, 2)]
    [InlineData("LineString", "[[0,0],[1,1],[2,0]]", GeoKind.LineString, 3)]
    [InlineData("MultiLineString", "[[[0,0],[1,1]],[[2,2],[3,3]]]", GeoKind.MultiLineString, 4)]
    [InlineData("Polygon", "[[[0,0],[4,0],[4,4],[0,0]]]", GeoKind.Polygon, 4)]
    [InlineData("MultiPolygon", "[[[[0,0],[1,0],[1,1],[0,0]]],[[[5,5],[6,5],[6,6],[5,5]]]]", GeoKind.MultiPolygon, 8)]
    public void TryParse_GeoJsonGeometry_ReadsKindAndVertices(string type, string coordinates, GeoKind kind, int vertices)
    {
        var geometry = One(Coords(type, coordinates));

        Assert.Equal(kind, geometry.Kind);
        Assert.Equal(vertices, geometry.VertexCount);
    }

    [Fact]
    public void TryParse_PolygonWithHole_KeepsBothRings()
    {
        var geometry = One(Coords("Polygon", "[[[0,0],[10,0],[10,10],[0,0]],[[1,1],[2,1],[2,2],[1,1]]]"));

        Assert.Equal(2, Assert.Single(geometry.Polygons).Rings.Count);
    }

    [Fact]
    public void TryParse_GeometryCollection_ReadsMembers()
    {
        var geometry = One("{\"type\":\"GeometryCollection\",\"geometries\":[{\"type\":\"Point\",\"coordinates\":[1,2]},{\"type\":\"LineString\",\"coordinates\":[[0,0],[1,1]]}]}");

        Assert.Equal(2, geometry.Children.Count);
        Assert.Equal(3, geometry.VertexCount);
    }

    [Fact]
    public void TryParse_FeatureCollection_KeepsPropertiesAndIds()
    {
        var features = Parse("""
            {"type":"FeatureCollection","features":[
              {"type":"Feature","id":"a","properties":{"name":"Paris","pop":2100000},"geometry":{"type":"Point","coordinates":[2.35,48.85]}},
              {"type":"Feature","properties":null,"geometry":null}]}
            """);

        Assert.Equal(2, features.Count);
        Assert.Equal("a", features[0].Id);
        Assert.Equal([new("name", "Paris"), new("pop", "2100000")], features[0].Properties);
        Assert.Equal("2", features[1].Id);
        Assert.Equal(0, features[1].Geometry.VertexCount);
    }

    [Theory]
    [InlineData("POINT (1 2)", GeoKind.Point, 1)]
    [InlineData("point(1 2)", GeoKind.Point, 1)]
    [InlineData("POINT Z (1 2 3)", GeoKind.Point, 1)]
    [InlineData("SRID=4326;POINT(1 2)", GeoKind.Point, 1)]
    [InlineData("MULTIPOINT (1 2, 3 4)", GeoKind.MultiPoint, 2)]
    [InlineData("MULTIPOINT ((1 2), (3 4))", GeoKind.MultiPoint, 2)]
    [InlineData("LINESTRING (0 0, 1.5 1, -2e1 3)", GeoKind.LineString, 3)]
    [InlineData("MULTILINESTRING ((0 0, 1 1), (2 2, 3 3))", GeoKind.MultiLineString, 4)]
    [InlineData("POLYGON ((0 0, 4 0, 4 4, 0 0), (1 1, 2 1, 2 2, 1 1))", GeoKind.Polygon, 8)]
    [InlineData("MULTIPOLYGON (((0 0, 1 0, 1 1, 0 0)), ((5 5, 6 5, 6 6, 5 5)))", GeoKind.MultiPolygon, 8)]
    [InlineData("GEOMETRYCOLLECTION (POINT (1 2), LINESTRING (0 0, 1 1))", GeoKind.GeometryCollection, 3)]
    [InlineData("POINT EMPTY", GeoKind.Point, 0)]
    public void TryParse_Wkt_ReadsKindAndVertices(string wkt, GeoKind kind, int vertices)
    {
        var geometry = One(wkt);

        Assert.Equal(kind, geometry.Kind);
        Assert.Equal(vertices, geometry.VertexCount);
    }

    [Fact]
    public void TryParse_WktCoordinates_AreReadInvariantly()
    {
        var point = One("POINT (1.5 -2.25)").Points[0];

        Assert.Equal(new GeoPoint(1.5, -2.25), point);
    }

    [Theory]
    [InlineData("")]
    [InlineData("hello")]
    [InlineData("POINT (1)")]
    [InlineData("POINT (1 2")]
    [InlineData("POINT (1 2) trailing")]
    [InlineData("CIRCLE (1 2)")]
    [InlineData("{\"type\":\"Point\"}")]
    [InlineData("{\"type\":\"Point\",\"coordinates\":[1]}")]
    [InlineData("{\"type\":\"Blob\",\"coordinates\":[]}")]
    [InlineData("{\"nope\":1}")]
    [InlineData("{\"type\":")]
    public void TryParse_InvalidInput_ReturnsFalseWithAMessage(string text)
    {
        Assert.False(GeometryParser.TryParse(text, out var features, out var error));
        Assert.Empty(features);
        Assert.False(string.IsNullOrEmpty(error));
    }

    private static Task<GeometryPreviewViewModel> Preview(params string[] values) =>
        GeometryPreviewViewModel.CreateAsync([.. values.Select((v, i) => new KeyValuePair<string, string>((i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), v))]);

    [Fact]
    public async Task Create_LongitudeLatitude_UsesWebMercatorAndBounds()
    {
        var vm = await Preview("POINT (2 48)", "POINT (-5 50)");

        Assert.Equal(GeometryStatus.Ready, vm.Status);
        Assert.Equal(GeoProjection.WebMercator, vm.Projection);
        Assert.Equal(new GeoBounds(-5, 48, 2, 50), vm.Bounds);
        Assert.Equal(["1", "2"], vm.Features.Select(f => f.Id));
        Assert.True(vm.ProjectedBounds.MaxY > vm.Bounds.MaxY);
        Assert.Equal(0, vm.Project(new GeoPoint(10, 0)).Y, 9);
    }

    [Fact]
    public async Task Create_CoordinatesOutsideDegrees_UsesPlanar()
    {
        var vm = await Preview("POINT (500000 4000000)", "POINT (1 2)");

        Assert.Equal(GeoProjection.Planar, vm.Projection);
        Assert.Equal(new GeoPoint(5, 6), vm.Project(new GeoPoint(5, 6)));
        Assert.Equal(vm.Bounds, vm.ProjectedBounds);
    }

    [Fact]
    public async Task Create_MixedValidAndInvalid_SkipsAndCounts()
    {
        var vm = await Preview("POINT (1 2)", "garbage");

        Assert.Equal(GeometryStatus.Ready, vm.Status);
        Assert.Single(vm.Features);
        Assert.Contains("1", vm.Message);
    }

    [Fact]
    public async Task Create_NothingReadable_IsInvalid()
    {
        var vm = await Preview("garbage");

        Assert.Equal(GeometryStatus.Invalid, vm.Status);
        Assert.NotNull(vm.Message);
    }

    [Fact]
    public async Task Create_NoPoint_IsEmpty()
    {
        Assert.Equal(GeometryStatus.Empty, (await Preview("POINT EMPTY")).Status);
        Assert.Equal(GeometryStatus.Empty, (await GeometryPreviewViewModel.CreateAsync([])).Status);
    }

    [Fact]
    public async Task Create_FeatureCollectionInOneCellAmongOthers_PrefixesIds()
    {
        var collection = "{\"type\":\"FeatureCollection\",\"features\":[{\"type\":\"Feature\",\"id\":\"x\",\"geometry\":{\"type\":\"Point\",\"coordinates\":[1,1]}},{\"type\":\"Feature\",\"geometry\":{\"type\":\"Point\",\"coordinates\":[2,2]}}]}";

        var vm = await Preview("POINT (0 0)", collection);

        Assert.Equal(["1", "2.x", "2.2"], vm.Features.Select(f => f.Id));
    }

    [Fact]
    public async Task Create_AboveTheVertexCap_ThinsByStrideKeepingEnds()
    {
        var line = "LINESTRING (" + string.Join(", ", Enumerable.Range(0, 1000).Select(i => $"{i} {i % 7}")) + ")";

        var vm = await GeometryPreviewViewModel.CreateAsync([new("1", line)], maxVertices: 100);

        Assert.Equal(1000, vm.VertexCount);
        Assert.True(vm.DrawnVertexCount <= 101);
        Assert.NotNull(vm.Notice);
        var drawn = vm.DrawnFeatures[0].Geometry.Lines[0];
        Assert.Equal(new GeoPoint(0, 0), drawn[0]);
        Assert.Equal(new GeoPoint(999, 999 % 7), drawn[^1]);
        Assert.Equal(1000, vm.Features[0].Geometry.VertexCount);
    }

    [Fact]
    public async Task Create_UnderTheCap_DrawsEverything()
    {
        var vm = await Preview("LINESTRING (0 0, 1 1, 2 2)");

        Assert.Null(vm.Notice);
        Assert.Same(vm.Features, vm.DrawnFeatures);
    }

    [Fact]
    public async Task PanZoomSelect_UpdateTheState()
    {
        var vm = await Preview("{\"type\":\"Feature\",\"properties\":{\"a\":\"b\"},\"geometry\":{\"type\":\"Point\",\"coordinates\":[10,20]}}");

        vm.ZoomInCommand.Execute(null);
        vm.Pan(1, -2);
        vm.SelectedFeature = vm.Features[0];

        Assert.Equal(2, vm.Zoom);
        Assert.Equal(new KeyValuePair<string, string>("a", "b"), Assert.Single(vm.SelectedProperties));
        vm.ZoomBy(1e12);
        Assert.Equal(GeometryPreviewViewModel.MaxZoom, vm.Zoom);
        vm.ZoomBy(1e-30);
        Assert.Equal(GeometryPreviewViewModel.MinZoom, vm.Zoom);
        vm.ResetViewCommand.Execute(null);
        Assert.Equal(1, vm.Zoom);
        Assert.Equal(vm.ProjectedBounds.MinX, vm.CenterX);
    }

    [Theory]
    [InlineData("POINT (1 2)", true)]
    [InlineData("  srid=4326;MultiPolygon(((0 0,1 0,1 1,0 0)))", true)]
    [InlineData("{\"type\":\"Point\",\"coordinates\":[1,2]}", true)]
    [InlineData("{\"type\":\"FeatureCollection\",\"features\":[]}", true)]
    [InlineData("{\"name\":\"x\"}", false)]
    [InlineData("hello", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void LooksLikeGeometry_ChecksOnlyTheStartOfTheText(string? text, bool expected) =>
        Assert.Equal(expected, GeometryParser.LooksLikeGeometry(text));
}
