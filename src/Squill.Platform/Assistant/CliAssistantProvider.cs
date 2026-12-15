using Squill.Platform.Processes;

namespace Squill.Platform.Assistant;

/// <summary>Answers through a locally installed AI CLI: the request text goes to its standard input, the reply is its standard output.</summary>
/// <param name="settings">Assistant settings.</param>
/// <param name="runner">Runs the program.</param>
public sealed class CliAssistantProvider(AssistantSettings settings, IBoundedProcessRunner runner) : IAssistantProvider
{
    private const int MaxOutputChars = 1_000_000;
    private const int MaxErrorChars = 500;

    /// <inheritdoc />
    public async Task<AssistantReply> CompleteAsync(AssistantRequest request, CancellationToken ct)
    {
        if (!settings.Enabled)
        {
            throw new AssistantException(AssistantErrorKind.Disabled, "The assistant is turned off.");
        }

        if (string.IsNullOrWhiteSpace(settings.Model) || string.IsNullOrWhiteSpace(settings.CliCommand))
        {
            throw new AssistantException(AssistantErrorKind.NotConfigured, "The command and the model must be set.");
        }

        var (program, args) = AssistantCliInvocation.Resolve(settings);
        var workDir = Path.Combine(Path.GetTempPath(), "squill-assistant", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(workDir);
        try
        {
            var result = await runner.RunAsync(
                new BoundedProcessRequest(program, args, AssistantCliPrompt.Format(request), workDir, TimeSpan.FromSeconds(settings.Clamp().CliTimeoutSeconds), MaxOutputChars), ct).ConfigureAwait(false);
            if (result.ExitCode != 0)
            {
                var err = result.StandardError.Length > MaxErrorChars ? result.StandardError[..MaxErrorChars] : result.StandardError;
                throw new AssistantException(AssistantErrorKind.CommandFailed, $"The command exited with code {result.ExitCode}.\n{err}");
            }

            if (result.OutputTruncated)
            {
                throw new AssistantException(AssistantErrorKind.BadResponse, "The reply is longer than 1,000,000 characters.");
            }

            var text = result.StandardOutput.Trim();
            return text.Length == 0
                ? throw new AssistantException(AssistantErrorKind.BadResponse, "The command wrote no reply.")
                : new AssistantReply(text, null, null);
        }
        catch (BoundedProcessException e)
        {
            throw e.Failure switch
            {
                BoundedProcessFailure.TimedOut => new AssistantException(AssistantErrorKind.Timeout, "The command took too long.", e),
                BoundedProcessFailure.UnsafeArgument => new AssistantException(AssistantErrorKind.NotConfigured, "An argument is not allowed for a batch file.", e),
                _ => new AssistantException(AssistantErrorKind.CommandNotFound, "The command could not be started.", e),
            };
        }
        finally
        {
            try
            {
                Directory.Delete(workDir, true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // best effort: a killed program may still hold the folder
            }
        }
    }
}
