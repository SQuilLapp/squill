namespace Squill.Platform.Processes;

/// <summary>What to run: a program, its argument list and the limits it runs under.</summary>
/// <param name="FileName">Absolute path or name of the program; never run through a shell.</param>
/// <param name="Arguments">Arguments passed one by one, never joined into a string.</param>
/// <param name="StandardInput">Text written to standard input as UTF-8 without BOM; <see langword="null"/> closes the input at once.</param>
/// <param name="WorkingDirectory">Directory the program starts in.</param>
/// <param name="Timeout">Time the program may run before its whole process tree is killed.</param>
/// <param name="MaxOutputChars">Characters of standard output kept; the rest is drained and dropped.</param>
public sealed record BoundedProcessRequest(
    string FileName,
    IReadOnlyList<string> Arguments,
    string? StandardInput,
    string WorkingDirectory,
    TimeSpan Timeout,
    int MaxOutputChars);

/// <summary>What a program wrote and how it ended.</summary>
/// <param name="ExitCode">Exit code of the program.</param>
/// <param name="StandardOutput">Standard output, at most <see cref="BoundedProcessRequest.MaxOutputChars"/> characters.</param>
/// <param name="StandardError">First 4,000 characters of standard error.</param>
/// <param name="OutputTruncated">Whether standard output was longer than the cap.</param>
public sealed record BoundedProcessResult(int ExitCode, string StandardOutput, string StandardError, bool OutputTruncated);

/// <summary>Why <see cref="IBoundedProcessRunner"/> did not produce a result.</summary>
public enum BoundedProcessFailure
{
    /// <summary>The program could not be started.</summary>
    StartFailed,
    /// <summary>The program ran longer than the timeout and was killed.</summary>
    TimedOut,
    /// <summary>An argument is not safe for a Windows batch file; nothing was started.</summary>
    UnsafeArgument,
}

/// <summary>A bounded process failed to start, was refused or timed out; the message never contains standard input or output.</summary>
public sealed class BoundedProcessException : Exception
{
    /// <summary>Initializes the exception.</summary>
    /// <param name="failure">Why the run failed.</param>
    /// <param name="detail">The start error or the refused argument rule; <see langword="null"/> when there is none.</param>
    public BoundedProcessException(BoundedProcessFailure failure, string? detail = null)
        : base($"Process failed: {failure}")
    {
        Failure = failure;
        Detail = detail;
    }

    /// <summary>Gets why the run failed.</summary>
    public BoundedProcessFailure Failure { get; }

    /// <summary>Gets the start error or the refused argument rule, if any.</summary>
    public string? Detail { get; }
}

/// <summary>Runs a third-party program without a shell, with a timeout, bounded output and a process-tree kill.</summary>
public interface IBoundedProcessRunner
{
    /// <summary>Runs the program and waits for it.</summary>
    /// <param name="request">The program and its limits.</param>
    /// <param name="ct">Cancellation token; cancelling kills the whole process tree.</param>
    /// <returns>Exit code and captured output.</returns>
    /// <exception cref="BoundedProcessException">The program did not start, was refused or timed out.</exception>
    /// <exception cref="OperationCanceledException">The caller cancelled.</exception>
    Task<BoundedProcessResult> RunAsync(BoundedProcessRequest request, CancellationToken ct);
}
