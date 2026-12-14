using Xunit;

namespace Squill.App.WinUI.Tests;

public class FilesPanelViewTests
{
    private static string Read(string file) => File.ReadAllText(Path.Combine("Xaml", file));

    [Fact]
    public void Files_view_is_code_built_with_a_tree_favorites_filter_and_context_menu()
    {
        var code = Read("FilesView.xaml.cs");
        foreach (var text in new[] { "FavoritesList", "files.filter", "new MenuFlyout()", "OnRowContextRequested", "OpenCommand", "ToggleFavoriteCommand", "AddFolderCommand", "RemoveFolderCommand", "Expand(folder)" })
            Assert.Contains(text, code);
        Assert.DoesNotContain("ItemsSource = files.Favorites", code);
        Assert.DoesNotContain("ItemsSource = files.Matches", code);
        var xaml = Read("FilesView.xaml");
        foreach (var text in new[] { "x:DataType=\"pn:ScriptNode\"", "HasUnrealizedChildren", "ExplorerTreeViewItemStyle", "Expanding=\"OnExpanding\"" })
            Assert.Contains(text, xaml);
    }

    [Fact]
    public void Editor_draws_bookmarks_through_a_line_decoration()
    {
        var code = Read("LoomSqlEditor.cs");
        foreach (var text in new[] { "SetBookmarks", "LinesDecorationsClassName", "IsWholeLine", "_bookmarks.Set" })
            Assert.Contains(text, code);
    }
}
