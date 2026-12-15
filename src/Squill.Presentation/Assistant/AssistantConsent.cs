using Squill.Platform.Assistant;
using Squill.Presentation.Localization;

namespace Squill.Presentation.Assistant;

/// <summary>The consent text shown when the assistant is turned on.</summary>
public static class AssistantConsent
{
    /// <summary>Builds the dialog title and body for the settings about to be turned on.</summary>
    /// <param name="settings">The provider and address the data would go to.</param>
    /// <returns>The title and the body paragraphs separated by blank lines.</returns>
    public static (string Title, string Body) Build(AssistantSettings settings)
    {
        if (settings.IsCli)
            return BuildCli(settings);
        var url = settings.EffectiveBaseUrl;
        var host = Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.Host : url;
        List<string> paragraphs =
        [
            UiText.Format(settings.IsLocal ? "assistant.consent.sentToLocal" : "assistant.consent.sentTo", host),
            UiText.Get("assistant.consent.sent"),
            UiText.Get("assistant.consent.neverSent"),
            UiText.Get("assistant.consent.preview"),
        ];
        if (!settings.IsLocal)
            paragraphs.Add(UiText.Get("assistant.consent.retention"));
        return (UiText.Get("assistant.consent.title"), string.Join("\n\n", paragraphs));
    }

    private static (string Title, string Body) BuildCli(AssistantSettings settings)
    {
        List<string> paragraphs =
        [
            UiText.Format("assistant.consent.sentToCli", Path.GetFileName(settings.CliCommand)),
            UiText.Get("assistant.consent.sent"),
            UiText.Get("assistant.consent.neverSent"),
            UiText.Get("assistant.consent.preview"),
            UiText.Get("assistant.consent.cliThirdParty"),
        ];
        if (!AssistantPreset.CliPresetFor(settings).DisablesTools)
            paragraphs.Add(UiText.Get("assistant.consent.cliTools"));
        paragraphs.Add(UiText.Get("assistant.consent.retention"));
        return (UiText.Get("assistant.consent.title"), string.Join("\n\n", paragraphs));
    }
}
