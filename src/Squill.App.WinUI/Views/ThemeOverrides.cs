using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Squill.DesignSystem;
using Windows.UI;

namespace Squill.App.WinUI.Views;

/// <summary>Writes a custom theme's colours into the token dictionaries of the application resources, and restores the built-in ones.</summary>
internal static class ThemeOverrides
{
    // Built-in colour of every key ever overridden, by "variant/key", so a later theme starts again from the shipped colours.
    private static readonly Dictionary<string, Color> Originals = [];

    /// <summary>Applies a theme over the built-in colours.</summary>
    /// <param name="resources">The application resources holding the generated token dictionaries.</param>
    /// <param name="theme">The theme, or <see langword="null"/> to restore the built-in colours.</param>
    /// <returns><see langword="true"/> when at least one colour changed, so hand-drawn visuals must be repainted.</returns>
    public static bool Apply(ResourceDictionary resources, ThemeFile? theme)
    {
        var changed = false;
        foreach (var variant in ThemeColors.Variants)
        {
            if (Find(resources, variant) is not { } dictionary)
                continue;
            var wanted = ThemeColors.For(theme, variant);
            foreach (var key in wanted.Keys.Concat(Originals.Keys.Where(k => k.StartsWith(variant + "/", StringComparison.Ordinal)).Select(k => k[(variant.Length + 1)..])).Distinct().ToList())
            {
                if (!dictionary.TryGetValue(key, out var current))
                    continue;
                Originals.TryAdd($"{variant}/{key}", (Color)current);
                var target = wanted.TryGetValue(key, out var argb) ? Parse(argb) : Originals[$"{variant}/{key}"];
                if ((Color)current == target)
                    continue;
                dictionary[key] = target;
                // The brushes read the colour once when resolved: mutate them too so live users update without a theme switch.
                if (dictionary.TryGetValue(key[..^"Color".Length] + "Brush", out var brush) && brush is SolidColorBrush solid)
                    solid.Color = target;
                changed = true;
            }
        }

        return changed;
    }

    private static Color Parse(string argb)
    {
        var v = Convert.ToUInt32(argb[1..], 16);
        return Color.FromArgb((byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v);
    }

    // The token dictionary is merged into the application resources, so its theme dictionaries sit one or more levels down.
    private static ResourceDictionary? Find(ResourceDictionary dictionary, string variant)
    {
        if (dictionary.ThemeDictionaries.TryGetValue(variant, out var theme) && theme is ResourceDictionary d && d.ContainsKey("SquillBgBaseColor"))
            return d;
        foreach (var merged in dictionary.MergedDictionaries)
        {
            if (Find(merged, variant) is { } found)
                return found;
        }

        return null;
    }
}
