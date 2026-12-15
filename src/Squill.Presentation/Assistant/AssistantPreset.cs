using Squill.Platform.Assistant;
using Squill.Presentation.Localization;

namespace Squill.Presentation.Assistant;

/// <summary>A provider and address the settings page can fill in with one choice.</summary>
/// <param name="Name">The name shown in the list.</param>
/// <param name="Provider">The API shape.</param>
/// <param name="BaseUrl">The base URL, empty for the provider's public address.</param>
/// <param name="IsCustom">Whether this is the "Custom" entry, which keeps the current values.</param>
public sealed record AssistantPreset(string Name, AssistantProviderKind Provider, string BaseUrl, bool IsCustom = false)
{
    /// <summary>Gets the presets in list order, "Custom" last (its name follows the language at call time).</summary>
    public static IReadOnlyList<AssistantPreset> All =>
    [
        new("OpenAI", AssistantProviderKind.OpenAiCompatible, ""),
        new("Anthropic", AssistantProviderKind.Anthropic, ""),
        new("Mistral", AssistantProviderKind.OpenAiCompatible, "https://api.mistral.ai/v1"),
        new("Ollama", AssistantProviderKind.OpenAiCompatible, "http://localhost:11434/v1"),
        new(UiText.Get("assistant.settings.preset.lmStudio"), AssistantProviderKind.OpenAiCompatible, "http://localhost:1234/v1"),
        new(UiText.Get("assistant.settings.preset.custom"), AssistantProviderKind.OpenAiCompatible, "", true),
    ];
}
