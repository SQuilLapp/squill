using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Squill.Platform.Git;
using Squill.Presentation.Localization;

namespace Squill.Presentation.Panels;

/// <summary>One changed file in the commit dialog.</summary>
public sealed partial class GitCommitItem(GitFileStatus status) : ObservableObject
{
    /// <summary>Gets the full path of the file.</summary>
    public string Path { get; } = status.Path;

    /// <summary>Gets the status letter.</summary>
    public char Letter { get; } = status.Letter;

    /// <summary>Gets or sets whether the file goes into the commit.</summary>
    [ObservableProperty]
    public partial bool IsChecked { get; set; } = true;
}

/// <summary>The commit dialog: a check list of the changed files and a message.</summary>
/// <param name="git">The Git client.</param>
/// <param name="status">The status of the working tree to commit from.</param>
/// <param name="onCommitted">Called after a successful commit, so the panel can refresh its marks.</param>
public sealed partial class GitCommitViewModel(IGitClient git, GitStatus status, Func<Task> onCommitted) : ViewModelBase
{
    /// <summary>Gets the changed files, all checked at first.</summary>
    public ObservableCollection<GitCommitItem> Items { get; } = [.. status.Files.Select(f => new GitCommitItem(f))];

    /// <summary>Gets or sets the commit message.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CommitCommand))]
    public partial string Message { get; set; } = "";

    /// <summary>Gets the error of the last attempt, such as the stderr of a failing hook; <see langword="null"/> when none.</summary>
    [ObservableProperty]
    public partial string? Error { get; private set; }

    /// <summary>Gets whether the commit was made and the dialog can close.</summary>
    [ObservableProperty]
    public partial bool IsDone { get; private set; }

    /// <summary>Commits the checked files with the message through Git, using the Git configuration of the user.</summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when Git returned.</returns>
    [RelayCommand(CanExecute = nameof(CanCommit))]
    public async Task CommitAsync(CancellationToken ct)
    {
        var paths = Items.Where(i => i.IsChecked).Select(i => i.Path).ToList();
        if (paths.Count == 0)
            return;
        try
        {
            await git.CommitAsync(status.TopLevel, paths, Message.Trim(), ct);
        }
        catch (GitException ex)
        {
            Error = UiText.Format("git.failed", ex.Message);
            return;
        }

        Error = null;
        IsDone = true;
        await onCommitted();
    }

    private bool CanCommit() => Message.Trim().Length > 0;
}
