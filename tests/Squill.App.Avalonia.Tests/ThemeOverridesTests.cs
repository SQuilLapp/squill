using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;
using Squill.App.Avalonia.Services;
using Squill.DesignSystem;
using Xunit;

namespace Squill.App.Avalonia.Tests;

[Collection("Headless")]
public sealed class ThemeOverridesTests
{
    private static ThemeFile Theme(string json) => ThemeFile.Parse(json).Theme!;

    [Fact]
    public void Colours_map_to_brush_keys_and_a_base_skips_the_other_variant()
    {
        var theme = Theme("""{"base":"dark","colors":{"accent":"#112233","accent-hover":"#11223344"}}""");
        var dark = ThemeOverrides.For(theme, "dark");
        Assert.Equal(Color.Parse("#FF112233"), dark["SquillAccentBrush"]);
        Assert.Equal(Color.Parse("#44112233"), dark["SquillAccentHoverBrush"]);
        Assert.Empty(ThemeOverrides.For(theme, "light"));
        Assert.Empty(ThemeOverrides.For(null, "dark"));
    }

    [Fact]
    public async Task Applying_a_theme_changes_the_live_brush_and_null_restores_it()
    {
        await Headless.Session.Dispatch(() =>
        {
            var app = Application.Current!;
            Color Accent(ThemeVariant v) => ((SolidColorBrush)(app.TryGetResource("SquillAccentBrush", v, out var b) ? b! : throw new InvalidOperationException())).Color;
            var builtIn = Accent(ThemeVariant.Dark);
            Assert.True(ThemeOverrides.Apply(app, Theme("""{"colors":{"accent":"#112233"}}""")));
            Assert.Equal(Color.Parse("#FF112233"), Accent(ThemeVariant.Dark));
            Assert.Equal(Color.Parse("#FF112233"), Accent(ThemeVariant.Light));
            Assert.True(ThemeOverrides.Apply(app, null));
            Assert.Equal(builtIn, Accent(ThemeVariant.Dark));
            Assert.False(ThemeOverrides.Apply(app, null));
        }, TestContext.Current.CancellationToken);
    }
}
