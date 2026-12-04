using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Squill.DesignSystem;

/// <summary>A custom theme: colour token overrides applied on top of the light or dark built-in theme.</summary>
/// <param name="Base">The built-in theme it overrides, <c>light</c> or <c>dark</c>; <see langword="null"/> applies to whichever theme is in effect.</param>
/// <param name="Colors">Replacement colours (<c>#RRGGBB</c> or <c>#RRGGBBAA</c>) by colour token name.</param>
public sealed record ThemeFile(string? Base, IReadOnlyDictionary<string, string> Colors)
{
    private const double MinimumContrast = 4.5;

    /// <summary>Parses and validates a theme file; never throws on bad content.</summary>
    /// <param name="json">Content of a <c>themes/&lt;name&gt;.json</c> file.</param>
    /// <returns>The theme (<see langword="null"/> when there are errors), the errors, and the contrast warnings.</returns>
    public static ThemeParseResult Parse(string json)
    {
        ThemeDto? dto;
        try
        {
            dto = JsonSerializer.Deserialize(json, ThemeJsonContext.Default.ThemeDto);
        }
        catch (JsonException ex)
        {
            return new(null, [ex.Message], []);
        }

        if (dto is null)
            return new(null, ["The theme file is empty."], []);

        var errors = new List<string>();
        var warnings = new List<string>();
        var b = dto.Base?.ToLowerInvariant();
        if (b is not (null or "light" or "dark"))
            errors.Add($"Unknown base '{dto.Base}': use 'light' or 'dark'.");

        var known = DesignTokens.Load().Themes["dark"];
        var colors = new Dictionary<string, string>();
        foreach (var (name, value) in dto.Colors ?? [])
        {
            if (!known.TryGetValue(name, out var builtIn) || !IsColor(builtIn))
                errors.Add($"Unknown colour token '{name}'.");
            else if (!TryRgba(value, out _))
                errors.Add($"Invalid colour '{value}' for '{name}': use #RRGGBB or #RRGGBBAA.");
            else
                colors[name] = value.ToUpperInvariant();
        }

        if (errors.Count > 0)
            return new(null, errors, warnings);

        var theme = new ThemeFile(b, colors);
        foreach (var mode in b is null ? new[] { "light", "dark" } : [b])
        {
            var ratio = theme.TextContrast(mode);
            if (ratio < MinimumContrast)
                warnings.Add(string.Create(CultureInfo.InvariantCulture, $"Text contrast on the {mode} surface is {ratio:0.0}:1, below {MinimumContrast}:1."));
        }

        return new(theme, errors, warnings);
    }

    /// <summary>Computes the contrast ratio of the text colour on the surface colour once the overrides apply.</summary>
    /// <param name="mode">The built-in theme the overrides apply to, <c>light</c> or <c>dark</c>.</param>
    /// <returns>The WCAG contrast ratio, from 1 to 21.</returns>
    public double TextContrast(string mode)
    {
        var tokens = DesignTokens.Load().Themes[mode];
        var surface = Rgb(Colors.GetValueOrDefault("bg-surface") ?? tokens["bg-surface"]);
        var text = Rgb(Colors.GetValueOrDefault("fg") ?? tokens["fg"]);
        var a = Luminance(Blend(text, surface));
        var b = Luminance(surface);
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    private static bool IsColor(string v) => v.StartsWith('#') || v.StartsWith("rgba", StringComparison.Ordinal);

    private static bool TryRgba(string s, out (double R, double G, double B, double A) rgba)
    {
        rgba = default;
        if (s.Length is not (7 or 9) || s[0] != '#' || !uint.TryParse(s.AsSpan(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var v))
            return false;
        if (s.Length == 7)
            v = (v << 8) | 0xFF;
        rgba = ((v >> 24) & 0xFF, (v >> 16) & 0xFF, (v >> 8) & 0xFF, (v & 0xFF) / 255.0);
        return true;
    }

    // Token values are "#RRGGBB" or "rgba(r,g,b,a)"; XamlGenerator.Argb normalises both to "#AARRGGBB".
    private static (double R, double G, double B, double A) Rgb(string css)
    {
        if (css.StartsWith('#') && TryRgba(css, out var c))
            return c;
        var argb = XamlGenerator.Argb(css);
        TryRgba("#" + argb[3..] + argb[1..3], out c);
        return c;
    }

    private static (double R, double G, double B, double A) Blend((double R, double G, double B, double A) f, (double R, double G, double B, double A) b) =>
        (f.R * f.A + b.R * (1 - f.A), f.G * f.A + b.G * (1 - f.A), f.B * f.A + b.B * (1 - f.A), 1);

    private static double Luminance((double R, double G, double B, double A) c)
    {
        static double Lin(double v)
        {
            v /= 255;
            return v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Lin(c.R) + 0.7152 * Lin(c.G) + 0.0722 * Lin(c.B);
    }
}

/// <summary>Outcome of <see cref="ThemeFile.Parse"/>.</summary>
/// <param name="Theme">The parsed theme, or <see langword="null"/> when <paramref name="Errors"/> is not empty.</param>
/// <param name="Errors">Problems that make the file unusable: bad JSON, unknown tokens, invalid colours.</param>
/// <param name="Warnings">Problems that do not block the theme, such as a low text contrast.</param>
public sealed record ThemeParseResult(ThemeFile? Theme, IReadOnlyList<string> Errors, IReadOnlyList<string> Warnings);

internal sealed record ThemeDto(string? Base, Dictionary<string, string>? Colors);

/// <summary>Source-generated JSON metadata for theme files.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true)]
[JsonSerializable(typeof(ThemeDto))]
internal sealed partial class ThemeJsonContext : JsonSerializerContext;
