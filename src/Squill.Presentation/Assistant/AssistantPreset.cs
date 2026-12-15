using Squill.Platform.Assistant;
using Squill.Presentation.Localization;

namespace Squill.Presentation.Assistant;

/// <summary>A provider and address the settings page can fill in with one choice.</summary>
/// <param name="Name">The name shown in the list.</param>
/// <param name="Provider">The API shape.</param>
/// <param name="BaseUrl">The base URL, empty for the provider's public address.</param>
/// <param name="IsCustom">Whether this is the HTTP "Custom" entry, which keeps the current values.</param>
/// <param name="Cli">The command line of an AI CLI entry, <see langword="null"/> for an HTTP provider.</param>
public sealed record AssistantPreset(string Name, AssistantProviderKind Provider, string BaseUrl, bool IsCustom = false, AssistantCliPreset? Cli = null)
{
    /// <summary>Gets the presets in list order: HTTP providers, the AI CLIs, then "Custom" (names follow the language at call time).</summary>
    public static IReadOnlyList<AssistantPreset> All =>
    [
        new("OpenAI", AssistantProviderKind.OpenAiCompatible, ""),
        new("Anthropic", AssistantProviderKind.Anthropic, ""),
        new("Mistral", AssistantProviderKind.OpenAiCompatible, "https://api.mistral.ai/v1"),
        new("Ollama", AssistantProviderKind.OpenAiCompatible, "http://localhost:11434/v1"),
        new(UiText.Get("assistant.settings.preset.lmStudio"), AssistantProviderKind.OpenAiCompatible, "http://localhost:1234/v1"),
        .. AssistantCliPresets.All.Select(c => new AssistantPreset(c.Program switch { "" => UiText.Get("assistant.settings.preset.customCommand"), "gemini" => c.Name, _ => c.Name + " (CLI)" }, AssistantProviderKind.Cli, "", false, c)),
        new(UiText.Get("assistant.settings.preset.custom"), AssistantProviderKind.OpenAiCompatible, "", true),
    ];

    /// <summary>Gets the CLI preset whose arguments equal the settings' arguments, otherwise the custom command.</summary>
    /// <param name="settings">CLI settings.</param>
    /// <returns>A preset of <see cref="AssistantCliPresets.All"/>.</returns>
    public static AssistantCliPreset CliPresetFor(AssistantSettings settings) =>
        AssistantCliPresets.All.FirstOrDefault(p => p.Program.Length > 0 && p.Arguments == settings.CliArguments) ?? AssistantCliPresets.All[^1];
}
