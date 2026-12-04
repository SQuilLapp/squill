using Squill.Platform.LocalHistory;

namespace Squill.Presentation.Query;

public sealed partial class QueryTabViewModel
{
    private readonly string _scratchId = Guid.NewGuid().ToString("N");

    /// <summary>Gets or sets where earlier versions of the script are kept; <see langword="null"/> keeps none.</summary>
    public ILocalHistoryStore? LocalHistoryStore { get; set; }

    /// <summary>Gets the key of the tab in the local history: the file path, or an id for a scratch tab.</summary>
    public string HistoryKey => FilePath ?? _scratchId;

    /// <summary>Gets whether the tab has something worth a periodic snapshot: unsaved changes, or a scratch tab with text.</summary>
    public bool NeedsSnapshot => FilePath is null ? _editor.Text.Length > 0 : IsModified;

    internal void ReportNoHistory() => StatusText = Localization.UiText.Get("localHistory.none");

    /// <summary>Stores the current text as a version in the local history; a failed write is ignored because history is a convenience.</summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the version is stored or skipped.</returns>
    public async Task SnapshotLocalHistoryAsync(CancellationToken ct)
    {
        if (LocalHistoryStore is not { } store)
            return;
        try
        {
            await store.SnapshotAsync(HistoryKey, _editor.Text, _time.GetUtcNow(), ct);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // history is a convenience: a failed write must not break editing or saving
        }
    }

    /// <summary>Replaces the whole script with an earlier version; the current text is kept in the history first.</summary>
    /// <param name="text">The text to restore.</param>
    /// <returns>A task that completes when the text is replaced.</returns>
    public async Task RestoreTextAsync(string text)
    {
        await SnapshotLocalHistoryAsync(CancellationToken.None);
        _editor.Text = text;
        _editor.FocusEditor();
    }
}
