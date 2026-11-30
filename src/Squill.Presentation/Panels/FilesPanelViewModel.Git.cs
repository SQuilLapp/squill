using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Squill.Platform.Git;
using Squill.Presentation.Localization;

namespace Squill.Presentation.Panels;

public sealed partial class FilesPanelViewModel
{
    private readonly Dictionary<string, char> _gitLetters = new(PathComparer);
    private readonly List<GitStatus> _gitStatuses = [];

    private static StringComparer PathComparer =>
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    /// <summary>Gets whether Git is installed; the heads hide every Git item when it is not.</summary>
    public bool IsGitAvailable => git is { IsAvailable: true };

    /// <summary>Gets or sets the commit dialog while it is open; the heads show it and set it back to <see langword="null"/> when closed.</summary>
    [ObservableProperty]
    public partial GitCommitViewModel? PendingCommit { get; set; }

    /// <summary>Reads the Git status of every script folder inside a working tree and sets the status letters of the rows; call on save and when the panel gets focus.</summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the rows are marked.</returns>
    [RelayCommand]
    public async Task RefreshGitAsync(CancellationToken ct)
    {
        _gitLetters.Clear();
        _gitStatuses.Clear();
        if (git is { IsAvailable: true })
        {
            foreach (var root in Roots)
            {
                if (await git.StatusAsync(root.Path, ct) is not { } status || _gitStatuses.Exists(s => string.Equals(s.TopLevel, status.TopLevel, PathComparison)))
                    continue;
                _gitStatuses.Add(status);
                foreach (var file in status.Files)
                    _gitLetters[file.Path] = file.Letter;
            }
        }

        foreach (var root in Roots)
            Mark(root);
        foreach (var node in Favorites.Concat(Matches))
            node.GitLetter = Letter(node.Path);
    }

    private bool _watchingSaves;

    // Refresh the marks when a script file is saved; called once from LoadAsync.
    private void WatchSaves()
    {
        if (_watchingSaves)
            return;
        _watchingSaves = true;
        void Watch(Query.QueryTabViewModel tab) => tab.FileSaved += path => _ = RefreshGitAsync(CancellationToken.None);
        foreach (var tab in workspace.Tabs)
            Watch(tab);
        workspace.Tabs.CollectionChanged += (_, e) =>
        {
            foreach (var tab in e.NewItems?.OfType<Query.QueryTabViewModel>() ?? [])
                Watch(tab);
        };
    }

    private char? Letter(string path) => _gitLetters.TryGetValue(path, out var letter) ? letter : null;

    private void Mark(ScriptNode node)
    {
        node.GitLetter = node.IsFolder ? null : Letter(node.Path);
        foreach (var child in node.Children)
            Mark(child);
    }

    [RelayCommand]
    private async Task CompareWithHeadAsync(ScriptNode? node)
    {
        if (git is null || node is not { IsFolder: false })
            return;
        try
        {
            var head = await git.ShowHeadAsync(node.Path, CancellationToken.None);
            if (head is null)
            {
                await dialogs.ShowErrorAsync(UiText.Get("git.compare"), UiText.Format("git.notInHead", node.Name));
                return;
            }

            var current = File.Exists(node.Path) ? await File.ReadAllTextAsync(node.Path) : "";
            workspace.OpenGitDiff(new GitDiffViewModel(node.Path, UiText.Format("git.diffTitle", node.Name), head, current));
        }
        catch (Exception ex) when (ex is GitException or IOException or UnauthorizedAccessException)
        {
            await dialogs.ShowErrorAsync(UiText.Get("git.compare"), UiText.Format("git.failed", ex.Message));
        }
    }

    [RelayCommand]
    private void Commit(ScriptNode? node)
    {
        if (git is null || node is null)
            return;
        var status = _gitStatuses.Find(s => node.Path.StartsWith(s.TopLevel, PathComparison));
        if (status is { Files.Count: > 0 })
            PendingCommit = new GitCommitViewModel(git, status, () => RefreshGitAsync(CancellationToken.None));
    }
}
