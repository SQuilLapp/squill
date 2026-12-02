using Xunit;

namespace Squill.App.WinUI.Tests;

public class PropertiesPanelCollapseTests
{
    [Fact]
    public void Main_window_has_a_right_rail_that_reopens_the_panel_and_the_panel_decides_its_own_visibility()
    {
        var xaml = File.ReadAllText("Xaml/MainWindow.xaml");
        var window = File.ReadAllText("Xaml/MainWindow.xaml.cs");
        var panel = File.ReadAllText("Xaml/PropertiesPanel.xaml.cs");

        Assert.Contains("x:Name=\"PropertiesRail\"", xaml);
        Assert.Contains("x:Name=\"RailProperties\"", xaml);
        Assert.Contains("TogglePropertiesPanelCommand", window);
        Assert.Contains("workspace.toggleProperties", window);
        Assert.Contains("_hasContent && !_userClosed", panel);
        Assert.Contains("CloseRequested", panel);
    }
}
