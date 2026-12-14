using Squill.Platform.Files;
using Squill.Platform.Git;
using Squill.Platform.Settings;
using Squill.Presentation.Compare;
using Squill.Presentation.Panels;
using Xunit;

namespace Squill.Presentation.Tests.Panels;

public sealed class FilesPanelGitTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"squill-filesgit-{Guid.NewGuid():N}");
    private readonly PanelsHost _host = new();
    private readonly FakeGit _git = new();
    private readonly FilesPanelViewModel _panel;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public FilesPanelGitTests()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, "a.sql"), "select 2\n");
        File.WriteAllText(Path.Combine(_dir, "b.sql"), "select 3\n");
        File.WriteAllText(Path.Combine(_dir, "c.sql"), "select 4\n");
        var settings = new Settings { Value = AppSettings.Default with { ScriptFolders = [_dir] } };
        _git.Status = new GitStatus(_dir, [new GitFileStatus(A, 'M'), new GitFileStatus(B, '?')]);
        _git.Head[A] = "select 1\n";
        _panel = new FilesPanelViewModel(settings, new Shell(), _host.Workspace, _host.Dialogs, Path.Combine(_dir, "default"), _git);
    }

    public void Dispose() => Directory.Delete(_dir, true);

    private string A => Path.Combine(_dir, "a.sql");

    private string B => Path.Combine(_dir, "b.sql");

    [Fact]
    public async Task Load_GitStatus_SetsLettersOnTheRows()
    {
        await _panel.LoadAsync(Ct);

        var letters = _panel.Roots[0].Children.ToDictionary(c => c.Name, c => c.GitLetter);
        Assert.Equal('M', letters["a.sql"]);
        Assert.Equal('?', letters["b.sql"]);
        Assert.Null(letters["c.sql"]);
    }

    [Fact]
    public async Task Load_GitMissing_ShowsNoLetterAndReportsUnavailable()
    {
        _git.Available = false;

        await _panel.LoadAsync(Ct);

        Assert.False(_panel.IsGitAvailable);
        Assert.All(_panel.Roots[0].Children, c => Assert.Null(c.GitLetter));
    }

    [Fact]
    public async Task CompareWithHead_ModifiedFile_OpensADiffTab()
    {
        await _panel.LoadAsync(Ct);

        await _panel.CompareWithHeadCommand.ExecuteAsync(_panel.Roots[0].Children.First(c => c.Name == "a.sql"));

        var diff = Assert.Single(_host.Workspace.GitDiffs);
        Assert.Contains(diff.Rows, r => r.Mark == LineMark.Changed && r.SourceText == "select 1" && r.TargetText == "select 2");
    }

    [Fact]
    public async Task CompareWithHead_FileNotInHead_ReportsInsteadOfOpening()
    {
        await _panel.LoadAsync(Ct);

        await _panel.CompareWithHeadCommand.ExecuteAsync(_panel.Roots[0].Children.First(c => c.Name == "b.sql"));

        Assert.Empty(_host.Workspace.GitDiffs);
        Assert.Single(_host.Dialogs.Errors);
    }

    [Fact]
    public async Task Commit_CheckedFilesAndMessage_CommitsAndRefreshes()
    {
        await _panel.LoadAsync(Ct);
        _panel.CommitCommand.Execute(_panel.Roots[0]);
        var commit = Assert.IsType<GitCommitViewModel>(_panel.PendingCommit);
        Assert.False(commit.CommitCommand.CanExecute(null));
        commit.Items.First(i => i.Path == B).IsChecked = false;
        commit.Message = "  update  ";
        _git.Status = new GitStatus(_dir, [new GitFileStatus(B, '?')]);

        await commit.CommitCommand.ExecuteAsync(null);

        Assert.True(commit.IsDone);
        Assert.Equal([A], _git.Committed!.Value.Paths);
        Assert.Equal("update", _git.Committed.Value.Message);
        Assert.Null(_panel.Roots[0].Children.First(c => c.Name == "a.sql").GitLetter);
    }

    [Fact]
    public async Task Commit_GitRefuses_ShowsTheErrorAndStaysOpen()
    {
        await _panel.LoadAsync(Ct);
        _panel.CommitCommand.Execute(_panel.Roots[0]);
        var commit = _panel.PendingCommit!;
        commit.Message = "m";
        _git.Failure = "hook-says-no";

        await commit.CommitCommand.ExecuteAsync(null);

        Assert.False(commit.IsDone);
        Assert.Contains("hook-says-no", commit.Error, StringComparison.Ordinal);
    }

    private sealed class FakeGit : IGitClient
    {
        public bool Available { get; set; } = true;

        public GitStatus? Status { get; set; }

        public Dictionary<string, string> Head { get; } = [];

        public string? Failure { get; set; }

        public (IReadOnlyList<string> Paths, string Message)? Committed { get; private set; }

        public bool IsAvailable => Available;

        public Task<GitStatus?> StatusAsync(string root, CancellationToken ct) => Task.FromResult(Available ? Status : null);

        public Task<string?> ShowHeadAsync(string path, CancellationToken ct) => Task.FromResult(Head.GetValueOrDefault(path));

        public Task CommitAsync(string root, IReadOnlyList<string> paths, string message, CancellationToken ct)
        {
            if (Failure is not null)
                throw new GitException(Failure);
            Committed = (paths, message);
            return Task.CompletedTask;
        }
    }

    private sealed class Settings : ISettingsStore
    {
        public AppSettings Value { get; set; } = AppSettings.Default;

        public ValueTask<AppSettings> LoadAsync(CancellationToken ct) => ValueTask.FromResult(Value);

        public ValueTask SaveAsync(AppSettings settings, CancellationToken ct)
        {
            Value = settings;
            return ValueTask.CompletedTask;
        }
    }

    private sealed class Shell : IFileShell
    {
        public void Trash(string path)
        {
        }

        public void Reveal(string path)
        {
        }
    }
}
