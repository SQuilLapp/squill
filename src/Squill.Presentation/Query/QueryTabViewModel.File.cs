using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Squill.Platform.Files;
using Squill.Presentation.Localization;

namespace Squill.Presentation.Query;

/// <summary>The answer to the question asked before closing a script file with unsaved changes.</summary>
public enum SaveChoice
{
    /// <summary>Save the file, then close.</summary>
    Save,

    /// <summary>Close and drop the changes.</summary>
    DontSave,

    /// <summary>Keep the tab open.</summary>
    Cancel,
}

public sealed partial class QueryTabViewModel
{
    private string _savedText = "";
    private string _lineEnding = Environment.NewLine;
    private (DateTime Written, long Length) _diskStamp;
    private IDisposable? _fileWatcher;

    /// <summary>Raised with the path after the tab loaded a file or saved to one; the workspace records it as a recent file.</summary>
    public event Action<string>? FileSaved;

    /// <summary>Gets the script file the tab is bound to; <see langword="null"/> for a scratch tab.</summary>
    [ObservableProperty]
    public partial string? FilePath { get; private set; }

    /// <summary>Gets whether the bound file changed on disk while the tab holds unsaved changes; the head offers <see cref="ReloadFromDiskCommand"/> or <see cref="KeepMineCommand"/>.</summary>
    [ObservableProperty]
    public partial bool HasDiskConflict { get; private set; }

    /// <summary>Loads a script file into the tab and binds the tab to it; the title becomes the file name.</summary>
    /// <param name="path">Path of the file.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <exception cref="IOException">The file cannot be read.</exception>
    public async Task LoadFileAsync(string path, CancellationToken ct)
    {
        var file = await ScriptFileIo.ReadAsync(path, ct);
        _editor.Text = file.Text;
        Bind(path, file.Text, file.LineEnding);
        await LoadBookmarksAsync(path, ct);
        FileSaved?.Invoke(path);
    }

    /// <summary>Saves the script, asking for a path when the tab has no file yet or <paramref name="saveAs"/> is set.</summary>
    /// <param name="saveAs">Always ask for a path.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns><see langword="true"/> when the file was written; <see langword="false"/> when the user cancelled or the write failed (the failure is reported).</returns>
    public async Task<bool> TrySaveAsync(bool saveAs, CancellationToken ct)
    {
        var path = FilePath;
        if (path is null || saveAs)
        {
            path = await _dialogs.PickSaveFileAsync(path is null ? "script" : Path.GetFileNameWithoutExtension(path), "sql");
            if (path is null)
                return false;
        }

        var text = ScriptFileIo.Normalize(_editor.Text);
        try
        {
            await ScriptFileIo.WriteAsync(path, text, _lineEnding, ct);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await _dialogs.ShowErrorAsync(UiText.Get("menu.save"), UiText.Format("file.saveFailed", Path.GetFileName(path), ex.Message));
            return false;
        }

        Bind(path, text, _lineEnding);
        PersistBookmarks();
        FileSaved?.Invoke(path);
        await SnapshotLocalHistoryAsync(ct);
        return true;
    }

    [RelayCommand]
    private async Task SaveAsync() => await TrySaveAsync(false, CancellationToken.None);

    [RelayCommand]
    private async Task SaveAsAsync() => await TrySaveAsync(true, CancellationToken.None);

    /// <summary>Compares the file with the disk and reacts: a change with no unsaved edits is loaded silently, with edits it raises <see cref="HasDiskConflict"/>. Called when the file watcher fires and when the tab gets the focus.</summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the check is done.</returns>
    public async Task CheckDiskAsync(CancellationToken ct)
    {
        if (FilePath is not { } path || HasDiskConflict || !TryStamp(path, out var stamp) || stamp == _diskStamp)
            return;
        ScriptFileContent disk;
        try
        {
            disk = await ScriptFileIo.ReadAsync(path, ct);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return;
        }

        if (disk.Text == _savedText)
        {
            _diskStamp = stamp;
        }
        else if (!IsModified)
        {
            _editor.Text = disk.Text;
            Bind(path, disk.Text, disk.LineEnding);
        }
        else
        {
            HasDiskConflict = true;
        }
    }

    [RelayCommand]
    private async Task ReloadFromDiskAsync()
    {
        if (FilePath is not { } path)
            return;
        try
        {
            var file = await ScriptFileIo.ReadAsync(path, CancellationToken.None);
            _editor.Text = file.Text;
            Bind(path, file.Text, file.LineEnding);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await _dialogs.ShowErrorAsync(UiText.Get("file.openTitle"), UiText.Format("file.openFailed", Path.GetFileName(path), ex.Message));
        }
    }

    [RelayCommand]
    private void KeepMine()
    {
        if (FilePath is { } path && TryStamp(path, out var stamp))
            _diskStamp = stamp;
        HasDiskConflict = false;
    }

    /// <summary>Stops watching the bound file; call when the tab is closed.</summary>
    public void ReleaseFile()
    {
        _fileWatcher?.Dispose();
        _fileWatcher = null;
    }

    private void Bind(string path, string text, string lineEnding)
    {
        _savedText = text;
        _lineEnding = lineEnding;
        _baselineText = _editor.Text;
        HasDiskConflict = false;
        if (TryStamp(path, out var stamp))
            _diskStamp = stamp;
        if (!string.Equals(FilePath, path, StringComparison.Ordinal))
        {
            ReleaseFile();
            _fileWatcher = FileChangeWatcher.Watch(path, () => _dispatcher.Post(() => _ = CheckDiskAsync(CancellationToken.None)));
        }

        FilePath = path;
        Title = Path.GetFileName(path);
        OnPropertyChanged(nameof(IsModified));
    }

    private static bool TryStamp(string path, out (DateTime, long) stamp)
    {
        var info = new FileInfo(path);
        stamp = info.Exists ? (info.LastWriteTimeUtc, info.Length) : default;
        return info.Exists;
    }
}
