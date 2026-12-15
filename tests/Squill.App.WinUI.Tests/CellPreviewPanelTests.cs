using Xunit;

namespace Squill.App.WinUI.Tests;

public class CellPreviewPanelTests
{
    [Fact]
    public void Sync_ComparesNormalizedText() =>
        Assert.Contains("NormalizeLineBreaks(", File.ReadAllText(Path.Combine("Xaml", "CellPreviewPanel.cs")));

    [Fact]
    public void Pane_shows_json_text_in_loomeditor()
    {
        var text = File.ReadAllText(Path.Combine("Xaml", "CellPreviewPanel.cs"));
        foreach (var needle in new[] { "UseHighlightedText", "JsonTextView", "WrapLines", "WrapLabel", "_text.Text = \"\"" })
            Assert.Contains(needle, text);
        Assert.DoesNotContain("ItemsSource", text);
    }

    [Fact]
    public void Json_text_view_uses_the_json_grammar_and_follows_the_theme()
    {
        var text = File.ReadAllText(Path.Combine("Xaml", "JsonTextView.cs"));
        foreach (var needle in new[] { "LanguageId = \"json\"", "FoldingEnabled = true", "LineNumbersEnabled = true", "MinimapEnabled = false", "ActualThemeChanged", "EditorTheme.Light", "ResetText(", "TabMovesFocus", "#if SQUILL_LOOMEDITOR" })
            Assert.Contains(needle, text);
        Assert.DoesNotContain("Application.Current.Resources[", text);
    }

    [Fact]
    public void Pane_paints_from_its_own_theme()
    {
        var text = File.ReadAllText(Path.Combine("Xaml", "CellPreviewPanel.cs"));
        foreach (var needle in new[] { "ActualThemeChanged", "Loaded", "Tokens.Brush(this, \"SquillBgSurfaceBrush\")", "Tokens.Brush(this, \"SquillFgBrush\")" })
            Assert.Contains(needle, text);
        Assert.DoesNotContain("Tokens.Brush(key)", text);
        Assert.DoesNotContain("Tokens.Brush(\"", text);
    }

    [Fact]
    public void Pane_caps_and_copies_whole_value()
    {
        var text = File.ReadAllText(Path.Combine("Xaml", "CellPreviewPanel.cs"));
        foreach (var needle in new[] { "IsTruncated", "CopyingToClipboard", "FullValue", "Notice", "FormatLabel", "Tokens.Brush(this, \"SquillFg3Brush\")" })
            Assert.Contains(needle, text);
    }

    [Fact]
    public void Pane_switches_between_text_and_tree()
    {
        var text = File.ReadAllText(Path.Combine("Xaml", "CellPreviewPanel.cs"));
        foreach (var needle in new[] { "JsonViewMode.Text", "JsonViewMode.Tree", "IsTreeShown", "json.viewText", "json.viewTree", "_tree.Attach(" })
            Assert.Contains(needle, text);
    }

    [Fact]
    public void Tree_list_is_a_virtualized_list_of_flat_rows_not_a_tree_view()
    {
        var text = File.ReadAllText(Path.Combine("Xaml", "JsonTreeList.cs"));
        Assert.DoesNotMatch("(?<![A-Za-z])TreeView(?![A-Za-z])|TreeViewNode", text);
        foreach (var needle in new[] { "ListView", "ContainerContentChanging", "SearchAsync", "Reveal(", "CopyRequested", "CopyPathCommand", "ShowMore()", "MoreText", "SquillSynStringBrush", "Tokens.Brush(this, " })
            Assert.Contains(needle, text);
        Assert.DoesNotContain("Tokens.Brush(\"", text);
    }

    [Fact]
    public void Pane_shows_the_binary_viewer_for_binary_cells()
    {
        var text = File.ReadAllText(Path.Combine("Xaml", "CellPreviewPanel.cs"));
        foreach (var needle in new[] { "_binary.Attach(m.Binary)", "m.IsBinary" })
            Assert.Contains(needle, text);
    }

    [Fact]
    public void Binary_viewer_has_hex_image_toggle_and_decodes_in_memory_with_a_hex_fallback()
    {
        var text = File.ReadAllText(Path.Combine("Xaml", "BinaryViewer.cs"));
        foreach (var needle in new[] { "ListView", "SetSourceAsync", "InMemoryRandomAccessStream", "binary.viewHex", "binary.viewImage", "binary.actualSize", "binary.imageFailed", "Stretch.Uniform", "Stretch.None", "SaveToFileCommand", "LoadFromFileCommand", "ImageWidth", "Tokens.Brush(this, " })
            Assert.Contains(needle, text);
        Assert.DoesNotContain("Tokens.Brush(\"", text);
    }

    [Fact]
    public void Pane_offers_a_map_toggle_for_geojson_and_wkt_values()
    {
        var text = File.ReadAllText(Path.Combine("Xaml", "CellPreviewPanel.cs"));
        foreach (var needle in new[] { "GeometryParser.LooksLikeGeometry", "geometry.viewMap", "_mapState.Toggle(", "_map.Attach" })
            Assert.Contains(needle, text);
    }

    [Fact]
    public void Geometry_canvas_builds_geometry_once_per_model_and_draws_under_a_transform()
    {
        var text = File.ReadAllText(Path.Combine("Xaml", "GeometryCanvas.cs"));
        foreach (var needle in new[] { "CanvasControl", "BuildShapes(", "_shapes ??=", "CanvasFilledRegionDetermination.Alternate", "PointerWheelChanged", "StrokeContainsPoint", "FillContainsPoint", "GeoProjection.WebMercator", "DrawScaleBar", "SelectedFeature", "ZoomBy(" })
            Assert.Contains(needle, text);
        Assert.DoesNotContain("Application.Current.Resources[", text);
    }

    [Fact]
    public void Geometry_viewer_has_fit_zoom_and_a_property_list_without_items_source()
    {
        var text = File.ReadAllText(Path.Combine("Xaml", "GeometryViewer.cs"));
        foreach (var needle in new[] { "ResetViewCommand", "geometry.fit", "geometry.featureId", "SelectedFeature", "PostgisHint" })
            Assert.Contains(needle, text);
        Assert.DoesNotContain("ItemsSource", text);
        Assert.Contains("geometry.viewAsMap", File.ReadAllText(Path.Combine("Xaml", "ColumnMenu.cs")));
    }

    [Fact]
    public void Chart_view_has_option_controls_without_items_source_and_the_canvas_uses_chart_tokens()
    {
        var view = File.ReadAllText(Path.Combine("Xaml", "ChartView.cs"));
        foreach (var needle in new[] { "chart.exportSvg", "ChartExporter.ToSvg", "ChartExporter.ToCsv", "PickSaveFileAsync", "model.RefreshAsync()", "YColumns" })
            Assert.Contains(needle, view);
        Assert.DoesNotContain("ItemsSource", view);
        var canvas = File.ReadAllText(Path.Combine("Xaml", "ChartCanvas.cs"));
        foreach (var needle in new[] { "CanvasControl", "SquillChart", "DrawPie", "DrawTooltip", "DrawLegend", "PointerMoved" })
            Assert.Contains(needle, canvas);
        Assert.DoesNotContain("Application.Current.Resources[", canvas);
        Assert.Contains("_charts.GetValue(", File.ReadAllText(Path.Combine("Xaml", "QueryTabView.cs")));
    }
}
