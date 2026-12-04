using Xunit;

namespace Squill.App.WinUI.Tests;

public class ForeignKeyMenuTests
{
    private static string Read(string file) => File.ReadAllText(Path.Combine("Xaml", file));

    [Fact]
    public void Grid_menu_and_Ctrl_B_follow_foreign_keys_without_ItemsSource()
    {
        var view = Read("QueryTabView.cs");
        foreach (var text in new[] { "ForeignKeyRequested", "results.fk.goTo", "results.fk.referencing", "OpenReferencedRowCommand", "OpenReferencingRowsCommand", "ForeignKeyColumns", "ForeignKeysAt" })
            Assert.Contains(text, view);
        var start = view.IndexOf("private static void AddKeyItems", StringComparison.Ordinal);
        Assert.DoesNotContain("ItemsSource", view[start..(start + 2500)]);
    }

    [Fact]
    public void Grid_canvas_draws_the_key_glyph_and_raises_Ctrl_B()
    {
        var canvas = Read("DataGridCanvas.cs");
        foreach (var text in new[] { "ForeignKeyColumns", "grid.followForeignKey", "ForeignKeyRequested", "no scroll or repaint on the old layout" })
            Assert.Contains(text, canvas);
    }

    [Fact]
    public void Grid_canvas_draws_and_hit_tests_the_cell_button_without_ForeignKeysAt()
    {
        var canvas = Read("DataGridCanvas.cs");
        foreach (var text in new[] { "GridFollowButton.Box", "GridFollowButton.TextRoom", "FollowCellRequested", "SquillAccentLineColor", "SquillAccentSoftColor", "InputSystemCursorShape.Hand" })
            Assert.Contains(text, canvas);
        Assert.DoesNotContain("ForeignKeysAt", canvas);
    }

    [Fact]
    public void Host_follows_cell_buttons_through_one_method_without_ItemsSource()
    {
        var view = Read("QueryTabView.cs");
        foreach (var text in new[] { "FollowChoicesAt", "FollowChoiceText", "FollowCellRequested", "NavigableColumns" })
            Assert.Contains(text, view);
        var start = view.IndexOf("private void FollowAt", StringComparison.Ordinal);
        Assert.True(start >= 0);
        var end = view.IndexOf("// Go to referenced row", start, StringComparison.Ordinal);
        Assert.DoesNotContain("ItemsSource", view[start..end]);
    }
}
