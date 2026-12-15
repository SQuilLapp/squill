using System.Diagnostics;
using System.Text;

namespace Squill.Platform.Processes;

/// <summary>The one place SQuilL starts a third-party program on behalf of the user: no shell, an argument list, UTF-8, a timeout and a process-tree kill.</summary>
public sealed class BoundedProcessRunner : IBoundedProcessRunner
{
    private const int MaxErrorChars = 4000;
    private static readonly System.Buffers.SearchValues<char> BatchUnsafe = System.Buffers.SearchValues.Create("\"%!^&|<>()`\r\n");

    /// <summary>Splits text into arguments: white space separates, double quotes group, a backslash is literal (Windows paths).</summary>
    /// <param name="text">The text; an unterminated quote is closed at the end.</param>
    /// <returns>The arguments; empty for an empty text.</returns>
    public static IReadOnlyList<string> SplitArguments(string text)
    {
        List<string> parts = [];
        StringBuilder current = new();
        var inQuotes = false;
        var started = false;
        foreach (var c in text ?? "")
        {
            if (c == '"')
            {
                inQuotes = !inQuotes;
                started = true;
            }
            else if (char.IsWhiteSpace(c) && !inQuotes)
            {
                if (started)
                    parts.Add(current.ToString());
                current.Clear();
                started = false;
            }
            else
            {
                current.Append(c);
                started = true;
            }
        }

        if (started)
            parts.Add(current.ToString());
        return parts;
    }

    /// <inheritdoc/>
    public async Task<BoundedProcessResult> RunAsync(BoundedProcessRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        GuardBatchFile(request);
        ProcessStartInfo info = new(request.FileName)
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            StandardInputEncoding = new UTF8Encoding(false),
            WorkingDirectory = request.WorkingDirectory,
        };
        foreach (var argument in request.Arguments)
            info.ArgumentList.Add(argument);

        using Process process = new() { StartInfo = info };
        try
        {
            process.Start();
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or PlatformNotSupportedException)
        {
            throw new BoundedProcessException(BoundedProcessFailure.StartFailed, ex.Message);
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(request.Timeout);
        var input = WriteInputAsync(process, request.StandardInput);
        var output = ReadBoundedAsync(process.StandardOutput, request.MaxOutputChars, timeout.Token);
        var error = ReadBoundedAsync(process.StandardError, MaxErrorChars, timeout.Token);
        try
        {
            await process.WaitForExitAsync(timeout.Token);
            await Task.WhenAll(input, output, error);
        }
        catch (OperationCanceledException)
        {
            Kill(process);
            ct.ThrowIfCancellationRequested();
            throw new BoundedProcessException(BoundedProcessFailure.TimedOut);
        }

        var (text, truncated) = await output;
        return new BoundedProcessResult(process.ExitCode, text, (await error).Text, truncated);
    }

    private static void GuardBatchFile(BoundedProcessRequest request)
    {
        // .NET runs a batch file through cmd.exe, whose quote parsing is unsafe for arbitrary text.
        if (!OperatingSystem.IsWindows()
            || !(request.FileName.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase) || request.FileName.EndsWith(".bat", StringComparison.OrdinalIgnoreCase)))
            return;
        if (request.Arguments.Any(a => a.AsSpan().IndexOfAny(BatchUnsafe) >= 0))
            throw new BoundedProcessException(BoundedProcessFailure.UnsafeArgument, "A batch file argument may not contain \" % ! ^ & | < > ( ) ` or a line break.");
    }

    private static async Task WriteInputAsync(Process process, string? text)
    {
        try
        {
            if (text is not null)
                await process.StandardInput.WriteAsync(text);
        }
        catch (IOException)
        {
            // The program closed its input early; its exit code tells the story.
        }
        finally
        {
            try
            {
                process.StandardInput.Close();
            }
            catch (IOException)
            {
                // Pipe already broken.
            }
        }
    }

    private static void Kill(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException)
        {
            // Already exited.
        }
    }

    private static async Task<(string Text, bool Truncated)> ReadBoundedAsync(StreamReader reader, int max, CancellationToken ct)
    {
        StringBuilder text = new();
        var truncated = false;
        var buffer = new char[4096];
        int read;
        while ((read = await reader.ReadAsync(buffer.AsMemory(), ct)) > 0)
        {
            var room = max - text.Length;
            if (read > room)
                truncated = true; // beyond the cap the rest is drained and dropped
            if (room > 0)
                text.Append(buffer, 0, Math.Min(read, room));
        }

        return (text.ToString(), truncated);
    }
}
