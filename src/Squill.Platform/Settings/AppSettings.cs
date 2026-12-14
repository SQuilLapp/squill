using Squill.Core;
using Squill.Platform.Assistant;

namespace Squill.Platform.Settings;

/// <summary>User preferences consumed by the view-models.</summary>
/// <param name="Theme">Requested color theme.</param>
/// <param name="EditorFontSize">Editor font size in points, between 8 and 32.</param>
/// <param name="MaxGridRows">Maximum number of rows kept in a result grid, between 1,000 and 10,000,000.</param>
/// <param name="FormatterKeywordCase">Keyword casing applied by the SQL formatter.</param>
/// <param name="Language">Requested display language; applied after a restart.</param>
/// <param name="UpdateFrequency">How often the application may check for updates on its own; nothing is checked until the user chose.</param>
/// <param name="UpdateChannel">Release channel followed for updates.</param>
/// <param name="ShowHomeAtStartup">Whether the home page opens at startup.</param>
/// <param name="HomeTipIndex">Index of the tip shown on the home page.</param>
/// <param name="HomeTipsHidden">Whether the home page tips are hidden.</param>
/// <param name="ScriptErrorPolicy">What running a whole script does when a statement fails; the starting value of each query tab.</param>
/// <param name="ScriptFolders">The script folders of the Files panel; <see langword="null"/> until the panel was first used, so the default folder is created once.</param>
/// <param name="FavoriteScripts">The files and folders pinned at the top of the Files panel.</param>
/// <param name="CustomTheme">Name of the custom theme (a preset or a file of the themes folder) applied over <paramref name="Theme"/>, or <see langword="null"/> for none.</param>
/// <param name="PropertiesPanelClosed">Whether the user closed the right-hand properties panel to its icon rail.</param>
/// <param name="Assistant">Opt-in AI assistant settings; <see langword="null"/> means the defaults (disabled).</param>
public sealed record AppSettings(
    ThemeMode Theme,
    double EditorFontSize,
    int MaxGridRows,
    KeywordCase FormatterKeywordCase,
    AppLanguage Language = AppLanguage.System,
    UpdateCheckFrequency UpdateFrequency = UpdateCheckFrequency.NotAsked,
    UpdateChannel UpdateChannel = UpdateChannel.Stable,
    bool ShowHomeAtStartup = true,
    int HomeTipIndex = 0,
    bool HomeTipsHidden = false,
    ScriptRunPolicy ScriptErrorPolicy = ScriptRunPolicy.Stop,
    IReadOnlyList<string>? ScriptFolders = null,
    IReadOnlyList<string>? FavoriteScripts = null,
    string? CustomTheme = null,
    bool PropertiesPanelClosed = false,
    AssistantSettings? Assistant = null)
{
    /// <summary>Gets the settings used when nothing has been saved.</summary>
    public static AppSettings Default { get; } = new(ThemeMode.System, 13, 1_000_000, KeywordCase.Upper);

    /// <summary>Returns a copy whose numeric values are forced into their allowed range.</summary>
    /// <returns>The clamped settings.</returns>
    public AppSettings Clamp() => this with
    {
        EditorFontSize = Math.Clamp(EditorFontSize, 8, 32),
        MaxGridRows = Math.Clamp(MaxGridRows, 1_000, 10_000_000),
        Assistant = Assistant?.Clamp(),
    };
}
