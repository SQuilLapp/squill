using Xunit;

namespace Squill.App.WinUI.Tests;

public class ResultHeaderViewTests
{
    [Theory]
    [InlineData("SquillIconUnlock")]
    [InlineData("SquillIconChart")]
    [InlineData("SquillIconDownload")]
    [InlineData("SquillIconMore")]
    public void Header_icons_exist(string icon) => Assert.Contains($"x:Key=\"{icon}\"", File.ReadAllText(Path.Combine("Styles", "Icons.xaml")));

    [Fact]
    public void Query_tab_picks_its_header_level_with_the_shared_rule_and_never_binds_items_sources()
    {
        var view = File.ReadAllText("Xaml/QueryTabView.cs");
        var start = view.IndexOf("private StackPanel BuildResultsHeader()", StringComparison.Ordinal);
        var end = view.IndexOf("private Grid BuildBanner()", StringComparison.Ordinal);

        Assert.Contains("ResultHeaderLayout.Choose(", view);
        Assert.DoesNotContain("CountShort", view);
        Assert.True(start >= 0 && end > start);
        Assert.DoesNotContain("ItemsSource", view[start..end]);
        Assert.Contains("TextWrapping.NoWrap", view);
    }

    [Fact]
    public void Search_box_moved_out_of_the_filter_bar_and_keeps_the_find_chip()
    {
        var search = File.ReadAllText("Xaml/ResultSearchBox.cs");
        var filter = File.ReadAllText("Xaml/FilterBar.cs");

        Assert.Contains("grid.find", search);
        Assert.DoesNotContain("ItemsSource", search);
        Assert.DoesNotContain("_search", filter);
    }
}
