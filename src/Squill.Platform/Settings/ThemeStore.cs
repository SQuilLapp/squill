using Squill.DesignSystem;

namespace Squill.Platform.Settings;

/// <summary>A theme the user can pick: a shipped preset or a file of the themes folder.</summary>
/// <param name="Name">Name shown and saved in <see cref="AppSettings.CustomTheme"/>: the file name without extension.</param>
/// <param name="IsPreset">Whether it ships with the application.</param>
/// <param name="Result">The parsed file; <see cref="ThemeParseResult.Theme"/> is <see langword="null"/> when it is invalid.</param>
public sealed record ThemeEntry(string Name, bool IsPreset, ThemeParseResult Result);

/// <summary>Lists the preset themes and the theme files of the <c>themes</c> folder, and imports new files.</summary>
/// <param name="paths">Application paths; the files live in <c>themes</c> under <see cref="AppPaths.DataDirectory"/>.</param>
public sealed class ThemeStore(AppPaths paths)
{
    /// <summary>Gets the folder holding the user's theme files.</summary>
    public string ThemesDirectory { get; } = Path.Combine(paths.DataDirectory, "themes");

    /// <summary>Lists the presets, then the user's files by name; a file that fails to parse is listed with its errors.</summary>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>The available themes; a user file shadows a preset of the same name.</returns>
    public async Task<IReadOnlyList<ThemeEntry>> ListAsync(CancellationToken ct)
    {
        var user = new List<ThemeEntry>();
        if (Directory.Exists(ThemesDirectory))
        {
            foreach (var file in Directory.EnumerateFiles(ThemesDirectory, "*.json").Order(StringComparer.OrdinalIgnoreCase))
                user.Add(new(Path.GetFileNameWithoutExtension(file), false, ThemeFile.Parse(await File.ReadAllTextAsync(file, ct))));
        }

        var presets = DesignTokens.PresetThemes()
            .Where(p => !user.Exists(u => string.Equals(u.Name, p.Key, StringComparison.OrdinalIgnoreCase)))
            .Select(p => new ThemeEntry(p.Key, true, ThemeFile.Parse(p.Value)));
        return [.. presets, .. user];
    }

    /// <summary>Finds one theme by name.</summary>
    /// <param name="name">The theme name, or <see langword="null"/>.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>The valid theme, or <see langword="null"/> when the name is unknown or its file is invalid.</returns>
    public async Task<ThemeFile?> FindAsync(string? name, CancellationToken ct) =>
        name is null ? null : (await ListAsync(ct)).FirstOrDefault(e => e.Name == name)?.Result.Theme;

    /// <summary>Copies a theme file into the themes folder after validating it.</summary>
    /// <param name="sourcePath">The file to import.</param>
    /// <param name="ct">Cancels the copy.</param>
    /// <returns>The name the theme has now; an existing file of the same name is replaced.</returns>
    /// <exception cref="InvalidDataException">The file is not a valid theme; the message lists the errors.</exception>
    public async Task<string> ImportAsync(string sourcePath, CancellationToken ct)
    {
        var text = await File.ReadAllTextAsync(sourcePath, ct);
        var result = ThemeFile.Parse(text);
        if (result.Theme is null)
            throw new InvalidDataException(string.Join(" ", result.Errors));

        Directory.CreateDirectory(ThemesDirectory);
        var name = Path.GetFileNameWithoutExtension(sourcePath);
        await File.WriteAllTextAsync(Path.Combine(ThemesDirectory, name + ".json"), text, ct);
        return name;
    }
}
