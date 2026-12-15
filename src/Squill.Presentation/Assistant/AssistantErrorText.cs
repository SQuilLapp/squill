using Squill.Platform.Assistant;
using Squill.Presentation.Localization;

namespace Squill.Presentation.Assistant;

/// <summary>Turns an assistant failure into the sentence shown to the user.</summary>
public static class AssistantErrorText
{
    /// <summary>Gives the localized text of a failure; AI CLI failures name the program, other kinds keep the exception message.</summary>
    /// <param name="ex">The failure.</param>
    /// <param name="settings">The settings the call used.</param>
    /// <returns>The text to show.</returns>
    public static string For(AssistantException ex, AssistantSettings settings)
    {
        var program = Path.GetFileName(settings.CliCommand);
        return ex.Kind switch
        {
            AssistantErrorKind.CommandNotFound => UiText.Format("assistant.cli.error.notFound", program),
            AssistantErrorKind.CommandFailed => UiText.Format("assistant.cli.error.failed", program, ex.Message),
            AssistantErrorKind.Timeout when settings.IsCli => UiText.Format("assistant.cli.error.timeout", program, settings.CliTimeoutSeconds),
            _ => ex.Message,
        };
    }
}
