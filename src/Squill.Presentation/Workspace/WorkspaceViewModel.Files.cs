using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Squill.Platform.Files;
using Squill.Platform.LocalHistory;
using Squill.Presentation.Compare;
using Squill.Presentation.Localization;
using Squill.Presentation.Palette;
using Squill.Presentation.Query;

namespace Squill.Presentation.Workspace;

public sealed partial class WorkspaceViewModel
{
    private static readonly StringComparison PathComparison =
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    /// <summary>Gets the open diff tabs of script files against <c>HEAD</c>.</summary>
    public ObservableCollection<Squill.Presentation.Panels.GitDiffViewModel> GitDiffs { get; } = [];

    /// <summary>Gets or sets the diff tab shown.</summary>
    [ObservableProperty]
    public partial Squill.Presentation.Panels.GitDiffViewModel? ActiveGitDiff { get; set; }

    /// <summary>Shows a diff tab, replacing the open one of the same file.</summary>
    /// <param name="diff">The diff to show.</param>
    public void OpenGitDiff(Squill.Presentation.Panels.GitDiffViewModel diff)
    {
        ArgumentNullException.ThrowIfNull(diff);
        foreach (var old in GitDiffs.Where(d => string.Equals(d.Path, diff.Path, PathComparison)).ToList())
            GitDiffs.Remove(old);
        GitDiffs.Add(diff);
        ActiveGitDiff = diff;
    }

    /// <summary>Closes a diff tab.</summary>
    /// <param name="diff">The tab to close.</param>
    [RelayCommand]
    private void CloseGitDiff(Squill.Presentation.Panels.GitDiffViewModel? diff)
    {
        if (diff is null || GitDiffs.IndexOf(diff) is var index && index < 0)
            return;
        GitDiffs.RemoveAt(index);
        if (ActiveGitDiff == diff)
            ActiveGitDiff = GitDiffs.Count == 0 ? null : GitDiffs[Math.Min(index, GitDiffs.Count - 1)];
    }

    /// <summary>Gets or sets the store of recent script files; <see langword="null"/> keeps no list.</summary>
    public IRecentFilesStore? RecentFilesStore { get; set; }

    /// <summary>Gets or sets where the line bookmarks of script files are kept; <see langword="null"/> keeps them in memory.</summary>
    public IBookmarkStore? BookmarkStore { get; set; }

    /// <summary>Opens the palette on the bookmarks of the active script (<c>Shift+F11</c>); choosing a row moves the caret there.</summary>
    [RelayCommand]
    private void ShowBookmarks()
    {
        Palette.Open();
        Palette.Text = UiText.Get("bookmark.search");
    }

    /// <summary>Lists the bookmarks of the active tab as palette rows that match a typed term.</summary>
    /// <param name="term">The typed text; empty returns nothing, so bookmarks never crowd the plain action list.</param>
    /// <returns>One row per matching bookmark, in line order.</returns>
    internal IReadOnlyList<PaletteItem> BookmarkItems(string term)
    {
        if (term.Length == 0 || ActiveTab is not { Bookmarks.Count: > 0 } tab)
            return [];
        List<PaletteItem> items = [];
        foreach (var line in tab.Bookmarks)
        {
            var title = UiText.Format("bookmark.row", line, tab.LineText(line));
            if (FuzzyMatcher.Match(title, term) is { } match)
            {
                var target = line;
                items.Add(new PaletteItem(
                    PaletteItemKind.Action, title, UiText.Get("menu.query"), null, null, null, "action",
                    match.Ranges, true, match.Score, (_, _) =>
                    {
                        tab.GoToLine(target);
                        return ValueTask.CompletedTask;
                    }));
            }
        }

        return items;
    }

    private ITimer? _historyTimer;
    private ILocalHistoryStore? _localHistoryStore;
    private (QueryTabViewModel Tab, List<(LocalHistoryVersion Version, string Label)> Rows)? _localVersions;

    /// <summary>Gets or sets where earlier versions of scripts are kept; setting it starts a snapshot of every dirty or scratch tab every 5 minutes.</summary>
    public ILocalHistoryStore? LocalHistoryStore
    {
        get => _localHistoryStore;
        set
        {
            _localHistoryStore = value;
            _historyTimer?.Dispose();
            _historyTimer = value is null ? null : _time.CreateTimer(
                _ => _dispatcher.Post(SnapshotAllTabs), null, TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(5));
            foreach (var tab in Tabs)
                tab.LocalHistoryStore = value;
        }
    }

    private void SnapshotAllTabs()
    {
        foreach (var tab in Tabs.Where(t => t.NeedsSnapshot))
            _ = tab.SnapshotLocalHistoryAsync(CancellationToken.None);
    }

    [RelayCommand]
    private async Task ShowLocalHistoryAsync()
    {
        if (ActiveTab is not { LocalHistoryStore: { } store } tab)
            return;
        var versions = await store.ListAsync(tab.HistoryKey, CancellationToken.None);
        if (versions.Count == 0)
        {
            tab.ReportNoHistory();
            return;
        }

        List<(LocalHistoryVersion, string)> rows = [];
        foreach (var version in versions.Take(50))
        {
            var text = await store.ReadAsync(version, CancellationToken.None);
            var first = LineDiff.Align(text, tab.Editor.Text).FirstOrDefault(r => r.Mark != LineMark.Same);
            var label = first is null ? UiText.Get("localHistory.same") : (first.SourceText ?? first.TargetText ?? "").Trim();
            rows.Add((version, label));
        }

        _localVersions = (tab, rows);
        Palette.Open();
        Palette.Text = UiText.Get("localHistory.search");
    }

    /// <summary>Lists the local history versions of the tab chosen with <c>Local history...</c> as palette rows; choosing one opens its diff against the current text.</summary>
    /// <param name="term">The typed text.</param>
    /// <returns>One row per version, newest first; nothing when the term is empty or no history was requested for the active tab.</returns>
    internal IReadOnlyList<PaletteItem> LocalHistoryItems(string term)
    {
        if (term.Length == 0 || _localVersions is not { } listed || listed.Tab != ActiveTab)
            return [];
        List<PaletteItem> items = [];
        foreach (var (version, label) in listed.Rows)
        {
            var title = UiText.Format("localHistory.row", version.Time.ToLocalTime(), version.Size, label);
            if (FuzzyMatcher.Match(title, term) is { } match)
            {
                var chosen = version;
                items.Add(new PaletteItem(
                    PaletteItemKind.Action, title, UiText.Get("menu.query"), null, null, null, "action",
                    match.Ranges, true, match.Score, async (_, ct) => await OpenLocalVersionAsync(listed.Tab, chosen, ct)));
            }
        }

        return items;
    }

    private async ValueTask OpenLocalVersionAsync(QueryTabViewModel tab, LocalHistoryVersion version, CancellationToken ct)
    {
        _localVersions = null;
        string text;
        try
        {
            text = await _localHistoryStore!.ReadAsync(version, ct);
        }
        catch (IOException)
        {
            tab.ReportNoHistory();
            return;
        }

        Squill.Presentation.Panels.GitDiffViewModel? diff = null;
        diff = new(
            tab.HistoryKey,
            UiText.Format("localHistory.diffTitle", version.Time.ToLocalTime()),
            text,
            tab.Editor.Text,
            async () =>
            {
                await tab.RestoreTextAsync(text);
                CloseGitDiff(diff);
                ActiveTab = tab;
            });
        OpenGitDiff(diff);
    }

    /// <summary>Gets the paths of the recent script files, newest first, for the File menu and the home page.</summary>
    public ObservableCollection<string> RecentFiles { get; } = [];

    /// <summary>Gets whether a script file tab holds changes that were not saved.</summary>
    public bool HasUnsavedFiles => Tabs.Any(t => t.FilePath is not null && t.IsModified);

    /// <summary>Gets whether closing the application needs a question first: an open transaction or an unsaved script file.</summary>
    public bool NeedsExitQuestion => HasOpenTransaction || HasUnsavedFiles;

    /// <summary>Reads the recent files from the store; call once at startup.</summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the list is filled.</returns>
    public async Task LoadRecentFilesAsync(CancellationToken ct)
    {
        if (RecentFilesStore is not { } store)
            return;
        RecentFiles.Clear();
        foreach (var file in await store.ListAsync(ct))
            RecentFiles.Add(file.Path);
    }

    [RelayCommand(CanExecute = nameof(HasSession))]
    private async Task OpenScriptAsync()
    {
        var path = await _dialogs.PickOpenFileAsync(UiText.Get("file.openTitle"), ["sql"]);
        if (path is not null)
            await OpenScriptFileAsync(path, CancellationToken.None);
    }

    [RelayCommand(CanExecute = nameof(HasSession))]
    private Task OpenRecentFileAsync(string? path) => path is null ? Task.CompletedTask : OpenScriptFileAsync(path, CancellationToken.None);

    /// <summary>Opens a script file in a query tab on the active connection, or shows the tab that already holds it.</summary>
    /// <param name="path">Path of the file.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the file is loaded or the failure is reported.</returns>
    public async Task OpenScriptFileAsync(string path, CancellationToken ct)
    {
        if (Tabs.FirstOrDefault(t => t.FilePath is { } open && string.Equals(open, path, PathComparison)) is { } existing)
        {
            ActiveTab = existing;
            return;
        }

        if (ActiveSession is not { } session)
        {
            await _dialogs.ShowErrorAsync(UiText.Get("file.openTitle"), UiText.Get("file.noConnection"));
            return;
        }

        var tab = AddTab(session, "");
        try
        {
            await tab.LoadFileAsync(path, ct);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Tabs.Remove(tab);
            tab.ReleaseFile();
            ActiveTab = Tabs.LastOrDefault(t => t.Session == session);
            if (RecentFilesStore is { } store)
                await store.ForgetAsync(path, CancellationToken.None);
            RecentFiles.Remove(path);
            await _dialogs.ShowErrorAsync(UiText.Get("file.openTitle"), UiText.Format("file.openFailed", Path.GetFileName(path), ex.Message));
        }
    }

    private async void OnFileSaved(string path)
    {
        var existing = RecentFiles.FirstOrDefault(p => string.Equals(p, path, PathComparison));
        if (existing is not null)
            RecentFiles.Remove(existing);
        RecentFiles.Insert(0, path);
        while (RecentFiles.Count > 20)
            RecentFiles.RemoveAt(RecentFiles.Count - 1);
        if (RecentFilesStore is { } store)
        {
            try
            {
                await store.TouchAsync(path, _time.GetUtcNow(), CancellationToken.None);
            }
            catch (IOException)
            {
                // the list is a convenience: a failed write must not break saving
            }
        }
    }

    /// <summary>Asks what to do with the unsaved changes of a script file tab.</summary>
    /// <param name="tab">The tab about to close.</param>
    /// <returns><see langword="true"/> when the tab may close: it was saved, the user dropped the changes, or it has nothing unsaved.</returns>
    private async Task<bool> ResolveUnsavedFileAsync(QueryTabViewModel tab)
    {
        if (tab.FilePath is null || !tab.IsModified)
            return true;
        return await _dialogs.AskSaveChangesAsync(tab.Title) switch
        {
            SaveChoice.Save => await tab.TrySaveAsync(false, CancellationToken.None),
            SaveChoice.DontSave => true,
            _ => false,
        };
    }
}
