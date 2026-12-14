using System.Diagnostics;
using Squill.Platform.Git;
using Xunit;

namespace Squill.Platform.Tests;

public sealed class GitClientTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"squill-git-{Guid.NewGuid():N}");
    private readonly GitClient _git = new();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        try
        {
            foreach (var file in Directory.EnumerateFiles(_dir, "*", SearchOption.AllDirectories))
                File.SetAttributes(file, FileAttributes.Normal);
            Directory.Delete(_dir, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or DirectoryNotFoundException)
        {
        }
    }

    [Fact]
    public void GitPath_whenFound_isAnAbsoluteExistingFile()
    {
        Assert.Equal(GitClient.GitPath is not null, _git.IsAvailable);
        if (GitClient.GitPath is { } path)
        {
            Assert.True(Path.IsPathRooted(path));
            Assert.True(File.Exists(path));
        }
    }

    [Fact]
    public void Parse_PorcelainV2_MapsLettersAndSkipsOriginalPathOfRename()
    {
        var output = string.Join(
            '\0',
            "1 .M N... 100644 100644 100644 aaa bbb a.sql",
            "1 A. N... 000000 100644 100644 000 bbb new file.sql",
            "1 .D N... 100644 100644 000000 aaa 000 gone.sql",
            "2 R. N... 100644 100644 100644 aaa bbb R100 renamed.sql",
            "old.sql",
            "u UU N... 100644 100644 100644 100644 a b c conflict.sql",
            "? untracked.sql",
            "! ignored.log",
            "");

        var files = GitPorcelain.Parse(output, Path.Combine(Path.GetTempPath(), "repo"));

        Assert.Equal(
            [('M', "a.sql"), ('A', "new file.sql"), ('D', "gone.sql"), ('R', "renamed.sql"), ('U', "conflict.sql"), ('?', "untracked.sql")],
            files.Select(f => (f.Letter, Path.GetFileName(f.Path))));
    }

    [Fact]
    public async Task Repository_StatusDiffAndCommit_WorkWithTheRealGit()
    {
        Assert.SkipUnless(_git.IsAvailable, "git is not installed");
        Directory.CreateDirectory(_dir);
        var scripts = Path.Combine(_dir, "scripts");
        Directory.CreateDirectory(scripts);
        Git("init");
        Git("config", "user.name", "Test");
        Git("config", "user.email", "test@example.com");
        Git("config", "commit.gpgsign", "false");
        var a = Path.Combine(scripts, "a.sql");
        var b = Path.Combine(scripts, "b.sql");
        File.WriteAllText(a, "select 1\n");
        Git("add", ".");
        Git("commit", "-m", "first");

        File.WriteAllText(a, "select 2\n");
        File.WriteAllText(b, "select 3\n");
        var status = await _git.StatusAsync(scripts, Ct);

        Assert.NotNull(status);
        Assert.Equal(
            [(a, 'M'), (b, '?')],
            status.Files.OrderBy(f => f.Path).Select(f => (f.Path, f.Letter)));
        Assert.Equal("select 1\n", await _git.ShowHeadAsync(a, Ct));
        Assert.Null(await _git.ShowHeadAsync(b, Ct));

        await _git.CommitAsync(scripts, [a, b], "second", Ct);

        Assert.Empty((await _git.StatusAsync(scripts, Ct))!.Files);
        Assert.Equal("select 2\n", await _git.ShowHeadAsync(a, Ct));
    }

    [Fact]
    public async Task Commit_FailingHook_SurfacesStderr()
    {
        Assert.SkipUnless(_git.IsAvailable, "git is not installed");
        Directory.CreateDirectory(_dir);
        Git("init");
        Git("config", "user.name", "Test");
        Git("config", "user.email", "test@example.com");
        Git("config", "commit.gpgsign", "false");
        var hook = Path.Combine(_dir, ".git", "hooks", "pre-commit");
        File.WriteAllText(hook, "#!/bin/sh\necho hook-says-no >&2\nexit 1\n");
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(hook, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute); // git skips non-executable hooks
        var file = Path.Combine(_dir, "x.sql");
        File.WriteAllText(file, "select 1\n");

        var ex = await Assert.ThrowsAsync<GitException>(() => _git.CommitAsync(_dir, [file], "msg", Ct));

        Assert.Contains("hook-says-no", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Status_FolderOutsideAnyRepository_IsNull()
    {
        Assert.SkipUnless(_git.IsAvailable, "git is not installed");
        Directory.CreateDirectory(_dir);
        // The temp folder of the machine is not expected to sit inside a working tree.
        Assert.Null(await _git.StatusAsync(_dir, Ct));
    }

    private void Git(params string[] args)
    {
        var info = new ProcessStartInfo("git") { WorkingDirectory = _dir, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var arg in args)
            info.ArgumentList.Add(arg);
        using var process = Process.Start(info)!;
        process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Assert.Equal(0, process.ExitCode);
    }
}
