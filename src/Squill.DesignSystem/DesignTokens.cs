namespace Squill.DesignSystem;

/// <summary>Gives access to the design tokens and the preset themes embedded in this assembly.</summary>
public static class DesignTokens
{
    private static readonly Lazy<TokenSet> Tokens = new(() => XamlGenerator.Load(ReadResource("squill.tokens.json")));

    /// <summary>Loads the built-in tokens (cached).</summary>
    /// <returns>The parsed <c>squill.tokens.json</c>.</returns>
    public static TokenSet Load() => Tokens.Value;

    /// <summary>Reads the preset themes shipped with the application.</summary>
    /// <returns>The preset theme files by name, such as <c>accent-blue</c>, as JSON text.</returns>
    public static IReadOnlyDictionary<string, string> PresetThemes() =>
        typeof(DesignTokens).Assembly.GetManifestResourceNames()
            .Where(n => n.StartsWith("themes/", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .ToDictionary(n => Path.GetFileNameWithoutExtension(n), ReadResource);

    private static string ReadResource(string name)
    {
        using var s = typeof(DesignTokens).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"Embedded resource '{name}' is missing.");
        using var r = new StreamReader(s);
        return r.ReadToEnd();
    }
}
