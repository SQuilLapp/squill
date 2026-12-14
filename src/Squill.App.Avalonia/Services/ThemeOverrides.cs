using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Squill.DesignSystem;

namespace Squill.App.Avalonia.Services;

/// <summary>Writes a custom theme's colours into the token brushes of the application resources, and restores the built-in ones.</summary>
internal static class ThemeOverrides
{
    private static readonly (string Name, ThemeVariant Variant)[] Variants = [("dark", ThemeVariant.Dark), ("light", ThemeVariant.Light)];

    // Built-in colour of every brush ever overridden, by "variant/key", so a later theme starts again from the shipped colours.
    private static readonly Dictionary<string, Color> Originals = [];

    /// <summary>Gets the brush keys and colours a theme overrides in one theme variant.</summary>
    /// <param name="theme">The custom theme, or <see langword="null"/> for none.</param>
    /// <param name="mode">The variant, <c>dark</c> or <c>light</c>.</param>
    /// <returns>Brush keys such as <c>SquillAccentBrush</c> with their colour; empty when the theme targets the other variant.</returns>
    public static Dictionary<string, Color> For(ThemeFile? theme, string mode)
    {
        var result = new Dictionary<string, Color>();
        if (theme is null || (theme.Base is not null && theme.Base != mode))
            return result;
        foreach (var (name, value) in theme.Colors)
            result[$"Squill{XamlGenerator.Pascal(name)}Brush"] = Color.Parse(value.Length == 9 ? "#" + value[7..] + value[1..7] : value); // theme files put the alpha last, Avalonia first
        return result;
    }

    /// <summary>Applies a theme over the built-in colours.</summary>
    /// <param name="resources">The application resources holding the generated token brushes.</param>
    /// <param name="theme">The theme, or <see langword="null"/> to restore the built-in colours.</param>
    /// <returns><see langword="true"/> when at least one colour changed, so hand-drawn canvases must be repainted.</returns>
    public static bool Apply(IResourceHost resources, ThemeFile? theme)
    {
        var changed = false;
        foreach (var (mode, variant) in Variants)
        {
            var wanted = For(theme, mode);
            foreach (var key in wanted.Keys.Concat(Originals.Keys.Where(k => k.StartsWith(mode + "/", StringComparison.Ordinal)).Select(k => k[(mode.Length + 1)..])).Distinct().ToList())
            {
                if (!resources.TryGetResource(key, variant, out var found) || found is not SolidColorBrush brush)
                    continue;
                Originals.TryAdd($"{mode}/{key}", brush.Color);
                var target = wanted.TryGetValue(key, out var color) ? color : Originals[$"{mode}/{key}"];
                if (brush.Color == target)
                    continue;
                // Mutating the shared brush updates every DynamicResource user; canvases that cache colours repaint on the variant flip.
                brush.Color = target;
                changed = true;
            }
        }

        return changed;
    }
}
