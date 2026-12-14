using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace Squill.Platform.Git;

/// <summary>The <see cref="IGitClient"/> that runs the <c>git</c> executable found on <c>PATH</c>: no shell, no library, 30 second timeout, stdin closed.</summary>
public sealed class GitClient : IGitClient
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    /// <inheritdoc/>
    public bool IsAvailable => GitPath is not null;

    /// <summary>Gets the absolute path of the <c>git</c> executable (<c>PATH</c> first, then the usual Windows install folders), or <see langword="null"/> when it is not installed.</summary>
    internal static string? GitPath { get; } = FindGit();

    /// <inheritdoc/>
    public async Task<GitStatus?> StatusAsync(string root, CancellationToken ct)
    {
        if (!IsAvailable)
            return null;
        try
        {
            var top = await RunAsync(root, ["rev-parse", "--show-toplevel"], ct);
            if (top.ExitCode != 0)
                return null;
            var topLevel = Path.GetFullPath(top.Output.Trim());
            var status = await RunAsync(root, ["status", "--porcelain=v2", "-z"], ct);
            return status.ExitCode == 0 ? new GitStatus(topLevel, GitPorcelain.Parse(status.Output, topLevel)) : null;
        }
        catch (GitException)
        {
            return null;
        }
    }

    /// <inheritdoc/>
    public async Task<string?> ShowHeadAsync(string path, CancellationToken ct)
    {
        // "./name" makes Git resolve the path against the working directory.
        var result = await RunAsync(Path.GetDirectoryName(path)!, ["show", "HEAD:./" + Path.GetFileName(path)], ct);
        return result.ExitCode == 0 ? result.Output : null;
    }

    /// <inheritdoc/>
    public async Task CommitAsync(string root, IReadOnlyList<string> paths, string message, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        if (paths.Count == 0)
            throw new GitException("No file selected.");
        await RunCheckedAsync(root, ["add", "--", .. paths], ct);
        await RunCheckedAsync(root, ["commit", "-m", message, "--", .. paths], ct);
    }

    private static async Task RunCheckedAsync(string dir, IReadOnlyList<string> args, CancellationToken ct)
    {
        var result = await RunAsync(dir, args, ct);
        if (result.ExitCode != 0)
            throw new GitException(string.IsNullOrWhiteSpace(result.Error) ? result.Output.Trim() : result.Error.Trim());
    }

    private static async Task<(int ExitCode, string Output, string Error)> RunAsync(string dir, IReadOnlyList<string> args, CancellationToken ct)
    {
        var info = new ProcessStartInfo(GitPath ?? throw new GitException("git was not found."))
        {
            WorkingDirectory = dir,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        info.Environment["GIT_TERMINAL_PROMPT"] = "0";
        info.ArgumentList.Add("-c");
        info.ArgumentList.Add("core.quotepath=false");
        foreach (var arg in args)
            info.ArgumentList.Add(arg);

        using var process = new Process { StartInfo = info };
        try
        {
            process.Start();
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or DirectoryNotFoundException)
        {
            throw new GitException(ex.Message, ex);
        }

        process.StandardInput.Close();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(Timeout);
        var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
        var error = process.StandardError.ReadToEndAsync(timeout.Token);
        try
        {
            await process.WaitForExitAsync(timeout.Token);
            return (process.ExitCode, await output, await error);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            process.Kill(true);
            throw new GitException("git timed out after 30 seconds (a hook may be waiting for input).");
        }
        catch (OperationCanceledException)
        {
            process.Kill(true);
            throw;
        }
    }

    private static string? FindGit()
    {
        var name = OperatingSystem.IsWindows() ? "git.exe" : "git";
        var dirs = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries).Select(d => d.Trim('"'));
        if (OperatingSystem.IsWindows())
            dirs = dirs.Concat([
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Git", "cmd"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Git", "cmd"),
            ]);
        foreach (var dir in dirs)
        {
            try
            {
                var candidate = Path.GetFullPath(Path.Combine(dir, name));
                if (File.Exists(candidate))
                    return candidate;
            }
            catch (ArgumentException)
            {
            }
        }

        return null;
    }
}
