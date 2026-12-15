using System.Globalization;
using Squill.Platform.Processes;

namespace Squill.Platform.Secrets;

/// <summary>Why <see cref="PasswordCommandRunner"/> could not produce a password.</summary>
public enum PasswordCommandFailure
{
    /// <summary>The command line is empty or has an unterminated quote.</summary>
    Invalid,
    /// <summary>The program could not be started.</summary>
    StartFailed,
    /// <summary>The program ran longer than the timeout and was killed.</summary>
    TimedOut,
    /// <summary>The program exited with a non-zero code.</summary>
    ExitCode,
    /// <summary>The program printed nothing but white space.</summary>
    EmptyOutput,
}

/// <summary>A password command failed; the exception never contains the standard output of the command.</summary>
public sealed class PasswordCommandException : Exception
{
    /// <summary>Initializes the exception.</summary>
    /// <param name="failure">Why the command failed.</param>
    /// <param name="detail">Exit code, or the start error; <see langword="null"/> when there is none.</param>
    /// <param name="standardError">Beginning of what the command wrote on standard error; <see langword="null"/> when nothing.</param>
    public PasswordCommandException(PasswordCommandFailure failure, string? detail = null, string? standardError = null)
        : base($"Password command failed: {failure}")
    {
        Failure = failure;
        Detail = detail;
        StandardError = standardError;
    }

    /// <summary>Gets why the command failed.</summary>
    public PasswordCommandFailure Failure { get; }

    /// <summary>Gets the exit code or the start error, if any.</summary>
    public string? Detail { get; }

    /// <summary>Gets the beginning of the standard error output, if any.</summary>
    public string? StandardError { get; }
}

/// <summary>Reads a password from the standard output of an external program run without a shell.</summary>
public interface IPasswordCommandRunner
{
    /// <summary>Runs the command and returns its trimmed standard output.</summary>
    /// <param name="commandLine">Program and arguments, split by <see cref="PasswordCommandRunner.Split"/>.</param>
    /// <param name="ct">Cancellation token; cancelling kills the program.</param>
    /// <returns>The password.</returns>
    /// <exception cref="PasswordCommandException">The command is invalid, failed, timed out or printed nothing.</exception>
    ValueTask<string> RunAsync(string commandLine, CancellationToken ct);
}

/// <summary>Runs the program with an argument list (no shell, no string concatenation), a closed standard input, a timeout and a bounded output; the output is never logged.</summary>
public sealed class PasswordCommandRunner : IPasswordCommandRunner
{
    private const int MaxChars = 65536;

    /// <summary>Initializes the runner.</summary>
    /// <param name="timeout">Time a command may run before it is killed; <see langword="null"/> for 10 seconds.</param>
    public PasswordCommandRunner(TimeSpan? timeout = null) => Timeout = timeout ?? TimeSpan.FromSeconds(10);

    /// <summary>Gets the time a command may run before it is killed.</summary>
    public TimeSpan Timeout { get; }

    /// <summary>Splits a command line into program and arguments: white space separates, double quotes group, a backslash is literal (Windows paths).</summary>
    /// <param name="commandLine">The command line.</param>
    /// <returns>The program followed by its arguments.</returns>
    /// <exception cref="PasswordCommandException">The line is empty or a quote is not closed.</exception>
    public static IReadOnlyList<string> Split(string commandLine)
    {
        var parts = BoundedProcessRunner.SplitArguments(commandLine);
        return (commandLine ?? "").Count(c => c == '"') % 2 != 0 || parts.Count == 0 || parts[0].Length == 0
            ? throw new PasswordCommandException(PasswordCommandFailure.Invalid)
            : parts;
    }

    /// <inheritdoc/>
    public async ValueTask<string> RunAsync(string commandLine, CancellationToken ct)
    {
        var parts = Split(commandLine);
        // Windows looks in the working directory before PATH: a neutral one stops a planted program.
        BoundedProcessRequest request = new(parts[0], [.. parts.Skip(1)], null, OperatingSystem.IsWindows() ? Environment.SystemDirectory : "/", Timeout, MaxChars);
        BoundedProcessResult result;
        try
        {
            result = await new BoundedProcessRunner().RunAsync(request, ct);
        }
        catch (BoundedProcessException ex)
        {
            throw new PasswordCommandException(ex.Failure == BoundedProcessFailure.TimedOut ? PasswordCommandFailure.TimedOut : PasswordCommandFailure.StartFailed, ex.Detail);
        }

        var errorText = result.StandardError.Trim();
        var shownError = errorText.Length == 0 ? null : errorText[..Math.Min(errorText.Length, 500)];
        if (result.ExitCode != 0)
            throw new PasswordCommandException(PasswordCommandFailure.ExitCode, result.ExitCode.ToString(CultureInfo.InvariantCulture), shownError);
        var password = result.StandardOutput.Trim();
        return password.Length == 0 ? throw new PasswordCommandException(PasswordCommandFailure.EmptyOutput, null, shownError) : password;
    }
}
