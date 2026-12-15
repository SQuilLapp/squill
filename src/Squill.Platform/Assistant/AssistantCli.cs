using System.Text;
using System.Text.RegularExpressions;
using Squill.Platform.NativeTools;
using Squill.Platform.Processes;

namespace Squill.Platform.Assistant;

/// <summary>A ready-made command line for a known AI CLI.</summary>
/// <param name="Name">Display name.</param>
/// <param name="Program">Program name looked up on <c>PATH</c>; empty for a custom command.</param>
/// <param name="Arguments">Argument template; <c>{model}</c> is replaced by the model setting.</param>
/// <param name="DisablesTools">Whether the arguments turn the CLI's own tools off.</param>
public sealed record AssistantCliPreset(string Name, string Program, string Arguments, bool DisablesTools);

/// <summary>The presets shared by the provider tests and the settings UI.</summary>
public static class AssistantCliPresets
{
    /// <summary>Gets every preset; the last one is the empty custom command.</summary>
    public static IReadOnlyList<AssistantCliPreset> All { get; } =
    [
        new("Claude Code", "claude", "-p --output-format text --model {model} --tools \"\" --strict-mcp-config --no-session-persistence", true),
        new("Codex", "codex", "exec --model {model} --sandbox read-only --skip-git-repo-check --color never -", false),
        new("Gemini CLI", "gemini", "--model {model}", false),
        new("Custom command", "", "", false),
    ];
}

/// <summary>Flattens a request into the text written to a CLI's standard input.</summary>
public static class AssistantCliPrompt
{
    /// <summary>Formats the request: system text, earlier messages with a role line, then the last message.</summary>
    /// <param name="request">The request.</param>
    /// <returns>The exact standard input text.</returns>
    public static string Format(AssistantRequest request)
    {
        var sb = new StringBuilder(request.System).Append("\n\n");
        for (var i = 0; i < request.Messages.Count; i++)
        {
            var m = request.Messages[i];
            if (i < request.Messages.Count - 1)
            {
                sb.Append(m.Role == "assistant" ? "Assistant:" : "User:").Append('\n').Append(m.Content).Append("\n\n");
            }
            else
            {
                sb.Append(m.Content);
            }
        }

        return sb.ToString();
    }
}

/// <summary>Turns CLI settings into a program path and an argument list.</summary>
public static partial class AssistantCliInvocation
{
    /// <summary>Resolves the program and arguments of a CLI setting.</summary>
    /// <param name="settings">The settings.</param>
    /// <returns>The program path and its arguments.</returns>
    /// <exception cref="AssistantException"><see cref="AssistantErrorKind.NotConfigured"/> for a bad model or placeholder, <see cref="AssistantErrorKind.CommandNotFound"/> when the program is not on <c>PATH</c>.</exception>
    public static (string Program, IReadOnlyList<string> Arguments) Resolve(AssistantSettings settings)
    {
        List<string> args = [];
        foreach (var arg in BoundedProcessRunner.SplitArguments(settings.CliArguments))
        {
            foreach (Match m in PlaceholderRegex().Matches(arg))
            {
                if (m.Value != "{model}")
                {
                    throw new AssistantException(AssistantErrorKind.NotConfigured, $"Unknown placeholder {m.Value}.");
                }
            }

            if (arg.Contains("{model}", StringComparison.Ordinal) && !ModelRegex().IsMatch(settings.Model))
            {
                throw new AssistantException(AssistantErrorKind.NotConfigured, "The model name has characters a command line cannot take.");
            }

            args.Add(arg.Replace("{model}", settings.Model, StringComparison.Ordinal));
        }

        var program = Path.IsPathRooted(settings.CliCommand) ? settings.CliCommand : NativeBackupTools.Find(settings.CliCommand);
        return program is null
            ? throw new AssistantException(AssistantErrorKind.CommandNotFound, $"The command {settings.CliCommand} was not found.")
            : (program, args);
    }

    /// <summary>Resolves the command line for display.</summary>
    /// <param name="settings">The settings.</param>
    /// <returns>The program and arguments, an argument with a space or empty in double quotes; <see langword="null"/> when it cannot be resolved.</returns>
    public static string? TryDescribe(AssistantSettings settings)
    {
        try
        {
            var (program, args) = Resolve(settings);
            return string.Join(' ', new[] { program }.Concat(args).Select(a => a.Length == 0 || a.Contains(' ') ? "\"" + a + "\"" : a));
        }
        catch (AssistantException)
        {
            return null;
        }
    }

    [GeneratedRegex(@"^[A-Za-z0-9._:/@-]+$")]
    private static partial Regex ModelRegex();

    [GeneratedRegex(@"\{[^{}]*\}")]
    private static partial Regex PlaceholderRegex();
}
