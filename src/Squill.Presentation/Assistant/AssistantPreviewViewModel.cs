using Squill.Platform.Assistant;
using Squill.Presentation.Localization;

namespace Squill.Presentation.Assistant;

/// <summary>One expander of the preview.</summary>
/// <param name="Title">The localized title.</param>
/// <param name="Text">The exact text of that part.</param>
/// <param name="IsExpanded">Whether it starts open.</param>
public sealed record AssistantPreviewSection(string Title, string Text, bool IsExpanded);

/// <summary>The texts of the "Review what will be sent" dialog, built from the exact request.</summary>
public sealed class AssistantPreviewViewModel
{
    /// <summary>Creates the view-model.</summary>
    /// <param name="preview">The request that waits for the user's confirmation.</param>
    public AssistantPreviewViewModel(AssistantPayloadPreview preview)
    {
        var settings = preview.Settings;
        var url = settings.EffectiveBaseUrl;
        HeaderText = settings.IsCli
            ? UiText.Format("assistant.preview.headerCli", Path.GetFileName(settings.CliCommand), settings.Model)
            : UiText.Format("assistant.preview.header", Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.Host : url, settings.Model);
        CliNoteText = settings.IsCli ? UiText.Get("assistant.preview.cliNote") : "";
        WarningText = preview.Warning is null ? "" : UiText.Get("assistant.preview.production");
        List<AssistantPreviewSection> sections = [];
        if (preview.CommandLine is { } command)
            sections.Add(new(UiText.Get("assistant.preview.part.command"), command, true));
        var history = preview.Parts.Where(p => p.Kind == AssistantPayloadPartKind.History).ToList();
        foreach (var part in preview.Parts)
        {
            switch (part.Kind)
            {
                case AssistantPayloadPartKind.History when history[0] == part:
                    sections.Add(new(UiText.Format("assistant.preview.part.history", history.Count), string.Join("\n\n", history.Select(h => h.Text)), false));
                    break;
                case AssistantPayloadPartKind.History:
                    break;
                default:
                    sections.Add(new(UiText.Format(Key(part.Kind), part.Count), part.Text, part.Kind is AssistantPayloadPartKind.Request or AssistantPayloadPartKind.Sql));
                    break;
            }
        }

        Sections = sections;
        SummaryText = UiText.Format("assistant.preview.summary", preview.Characters, preview.EstimatedTokens);
    }

    /// <summary>Gets the line naming the host and the model.</summary>
    public string HeaderText { get; }

    /// <summary>Gets the notice that the program is not part of SQuilL and receives the text below on its standard input, empty for an HTTP provider.</summary>
    public string CliNoteText { get; }

    /// <summary>Gets the Production warning, empty on other connections.</summary>
    public string WarningText { get; }

    /// <summary>Gets the parts in the order they are sent.</summary>
    public IReadOnlyList<AssistantPreviewSection> Sections { get; }

    /// <summary>Gets the size line of the whole request.</summary>
    public string SummaryText { get; }

    /// <summary>Gets the reminder that nothing leaves before the user confirms.</summary>
    public string NoteText { get; } = UiText.Get("assistant.preview.note");

    private static string Key(AssistantPayloadPartKind kind) => kind switch
    {
        AssistantPayloadPartKind.System => "assistant.preview.part.system",
        AssistantPayloadPartKind.Database => "assistant.preview.part.database",
        AssistantPayloadPartKind.Schema => "assistant.preview.part.schema",
        AssistantPayloadPartKind.Sql => "assistant.preview.part.sql",
        AssistantPayloadPartKind.SampleRows => "assistant.preview.part.sampleRows",
        _ => "assistant.preview.part.request",
    };
}
