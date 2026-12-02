using Xunit;

namespace Squill.App.WinUI.Tests;

public class CellPreviewPanelTests
{
    [Fact]
    public void Sync_ComparesNormalizedText() =>
        Assert.Contains("NormalizeLineBreaks(", File.ReadAllText(Path.Combine("Xaml", "CellPreviewPanel.cs")));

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
}
