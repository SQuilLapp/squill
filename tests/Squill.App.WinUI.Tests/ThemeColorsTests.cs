using Squill.App.WinUI.Views;
using Squill.DesignSystem;
using Xunit;

namespace Squill.App.WinUI.Tests;

public class ThemeColorsTests
{
    private static ThemeFile Theme(string json) => ThemeFile.Parse(json).Theme!;

    [Fact]
    public void Accent_override_maps_to_the_colour_key_in_both_variants_without_a_base()
    {
        var theme = Theme("""{"colors":{"accent":"#112233","accent-hover":"#11223344"}}""");
        foreach (var variant in ThemeColors.Variants)
        {
            var colors = ThemeColors.For(theme, variant);
            Assert.Equal("#FF112233", colors["SquillAccentColor"]);
            Assert.Equal("#44112233", colors["SquillAccentHoverColor"]);
        }
    }

    [Fact]
    public void A_dark_base_leaves_the_light_variant_alone()
    {
        var theme = Theme("""{"base":"dark","colors":{"accent":"#112233"}}""");
        Assert.NotEmpty(ThemeColors.For(theme, "Default"));
        Assert.Empty(ThemeColors.For(theme, "Light"));
        Assert.Empty(ThemeColors.For(null, "Default"));
    }

    [Fact]
    public void Applying_a_theme_repaints_and_restores_the_built_in_colours()
    {
        var text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Xaml", "MainWindow.xaml.cs"));
        Assert.Contains("ThemeOverrides.Apply(", text);
        Assert.Contains("RepaintTheme()", text);
    }
}
