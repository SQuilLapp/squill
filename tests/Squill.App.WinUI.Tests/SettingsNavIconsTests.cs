using System.Text.RegularExpressions;
using Xunit;

namespace Squill.App.WinUI.Tests;

public class SettingsNavIconsTests
{
    private static readonly Regex NavCall = new(@"Nav\((?<item>\w+), ""(?<icon>\w+)"", ""[\w.]+""\);");

    private static Dictionary<string, string> NavIcons() =>
        NavCall.Matches(File.ReadAllText(Path.Combine("Xaml", "SettingsWindow.xaml.cs")))
            .ToDictionary(m => m.Groups["item"].Value, m => m.Groups["icon"].Value);

    [Fact]
    public void Every_section_has_its_own_icon()
    {
        var icons = NavIcons();
        Assert.Equal(6, icons.Count);
        Assert.Equal(6, icons.Values.Distinct().Count());
    }

    [Theory]
    [InlineData("NavKeymap", "SquillIconKeyboard")]
    [InlineData("NavAssistant", "SquillIconSparkle")]
    [InlineData("NavAdvanced", "SquillIconSliders")]
    public void New_icons_are_used_and_defined(string item, string key)
    {
        Assert.Equal(key, NavIcons()[item]);
        Assert.Contains($"x:Key=\"{key}\"", File.ReadAllText(Path.Combine("Styles", "Icons.xaml")));
    }
}
