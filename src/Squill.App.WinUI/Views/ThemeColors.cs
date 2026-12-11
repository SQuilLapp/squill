using Squill.DesignSystem;

namespace Squill.App.WinUI.Views;

/// <summary>Maps a custom theme onto the colour resource keys of the generated token dictionaries.</summary>
internal static class ThemeColors
{
    /// <summary>The theme dictionary key of the dark colours (the WinUI default variant) and of the light ones.</summary>
    public static readonly string[] Variants = ["Default", "Light"];

    /// <summary>Gets the colours a theme overrides in one theme dictionary.</summary>
    /// <param name="theme">The custom theme, or <see langword="null"/> for none.</param>
    /// <param name="variant">The theme dictionary key: <c>Default</c> (dark) or <c>Light</c>.</param>
    /// <returns>Colour resource keys such as <c>SquillAccentColor</c> with their <c>#AARRGGBB</c> value; empty when the theme targets the other variant.</returns>
    public static Dictionary<string, string> For(ThemeFile? theme, string variant)
    {
        var result = new Dictionary<string, string>();
        var mode = variant == "Light" ? "light" : "dark";
        if (theme is null || (theme.Base is not null && theme.Base != mode))
            return result;
        foreach (var (name, value) in theme.Colors)
            result[$"Squill{XamlGenerator.Pascal(name)}Color"] = value.Length == 9 ? "#" + value[7..] + value[1..7] : XamlGenerator.Argb(value); // theme files put the alpha last, XAML first
        return result;
    }
}
