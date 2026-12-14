using Xunit;

namespace Squill.DesignSystem.Tests;

public sealed class ThemeFileTests
{
    [Fact]
    public void Parse_ValidFile_ReturnsTheme()
    {
        var r = ThemeFile.Parse("""{ "base": "Dark", "colors": { "accent": "#ff0000" } }""");

        Assert.Empty(r.Errors);
        Assert.Equal("dark", r.Theme!.Base);
        Assert.Equal("#FF0000", r.Theme.Colors["accent"]);
    }

    [Fact]
    public void Parse_UnknownToken_IsReported()
    {
        var r = ThemeFile.Parse("""{ "colors": { "nope": "#FF0000" } }""");

        Assert.Null(r.Theme);
        Assert.Contains("nope", Assert.Single(r.Errors));
    }

    [Theory]
    [InlineData("red")]
    [InlineData("#12345")]
    [InlineData("#GGGGGG")]
    public void Parse_InvalidColor_IsReported(string color)
    {
        var r = ThemeFile.Parse($$"""{ "colors": { "accent": "{{color}}" } }""");

        Assert.Null(r.Theme);
        Assert.Single(r.Errors);
    }

    [Fact]
    public void Parse_BadJsonOrBase_IsReportedNotThrown()
    {
        Assert.Single(ThemeFile.Parse("{ nope").Errors);
        Assert.Single(ThemeFile.Parse("""{ "base": "blue" }""").Errors);
    }

    [Fact]
    public void Parse_LowContrastText_WarnsButKeepsTheme()
    {
        var r = ThemeFile.Parse("""{ "base": "dark", "colors": { "fg": "#16171C" } }""");

        Assert.NotNull(r.Theme);
        Assert.Contains("contrast", Assert.Single(r.Warnings));
    }

    [Fact]
    public void Parse_BuiltInColors_HaveNoWarning() =>
        Assert.Empty(ThemeFile.Parse("""{ "colors": { "accent": "#2F6FED" } }""").Warnings);

    [Fact]
    public void PresetThemes_AllLoadWithoutErrors()
    {
        var presets = DesignTokens.PresetThemes();

        Assert.Equal(["accent-blue", "accent-green", "accent-orange", "accent-purple"], presets.Keys);
        foreach (var json in presets.Values)
        {
            var r = ThemeFile.Parse(json);
            Assert.NotNull(r.Theme);
            Assert.Contains("accent", r.Theme.Colors.Keys);
        }
    }
}
