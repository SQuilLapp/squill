using CommunityToolkit.Mvvm.Input;
using Squill.Core;
using Squill.Platform.Files;
using Squill.Presentation.Localization;

namespace Squill.Presentation.Query;

public sealed partial class QueryTabViewModel
{
    private readonly List<int> _bookmarks = [];
    private string _bookmarkText = "";

    /// <summary>Raised after <see cref="Bookmarks"/> changed.</summary>
    public event Action? BookmarksChanged;

    /// <summary>Gets or sets where the bookmarks of a file tab are kept between sessions; <see langword="null"/> keeps them in memory only (scratch tabs always do).</summary>
    public IBookmarkStore? BookmarkStore { get; set; }

    /// <summary>Gets the bookmarked lines, 1-based and ascending; they follow the text when lines are inserted or removed above them.</summary>
    public IReadOnlyList<int> Bookmarks => _bookmarks;

    /// <summary>Raised when the user asks to list the bookmarks (<c>Shift+F11</c>); the workspace opens the palette on them.</summary>
    public event Action? BookmarksRequested;

    /// <summary>Asks the workspace to list the bookmarks in the palette.</summary>
    [RelayCommand]
    private void ShowBookmarks() => BookmarksRequested?.Invoke();

    /// <summary>Adds a bookmark on the caret line, or removes the one that is there (<c>F11</c>).</summary>
    [RelayCommand]
    private void ToggleBookmark()
    {
        var line = LineAt(_editor.Text, _editor.CaretOffset);
        if (!_bookmarks.Remove(line))
        {
            _bookmarks.Add(line);
            _bookmarks.Sort();
        }

        RaiseBookmarksChanged();
    }

    /// <summary>Moves the caret to the next bookmark after the caret line, wrapping to the first.</summary>
    [RelayCommand]
    private void NextBookmark() => MoveToBookmark(1);

    /// <summary>Moves the caret to the previous bookmark before the caret line, wrapping to the last.</summary>
    [RelayCommand]
    private void PreviousBookmark() => MoveToBookmark(-1);

    /// <summary>Moves the caret to the start of a line, as a bookmark row of the palette does.</summary>
    /// <param name="line">The 1-based line; clamped to the script.</param>
    public void GoToLine(int line)
    {
        var text = _editor.Text;
        var offset = 0;
        for (var current = 1; current < line; current++)
        {
            var next = text.IndexOf('\n', offset);
            if (next < 0)
                break;
            offset = next + 1;
        }

        _editor.CaretOffset = offset;
        _editor.Selection = new TextRange(offset, 0);
        _editor.FocusEditor();
    }

    /// <summary>Gets the text of a line, trimmed, for the palette rows.</summary>
    /// <param name="line">The 1-based line.</param>
    /// <returns>The trimmed text; empty when the line does not exist.</returns>
    public string LineText(int line)
    {
        var lines = _editor.Text.Split('\n');
        return line >= 1 && line <= lines.Length ? lines[line - 1].Trim() : "";
    }

    private void MoveToBookmark(int direction)
    {
        if (_bookmarks.Count == 0)
        {
            StatusText = UiText.Get("bookmark.none");
            return;
        }

        var current = LineAt(_editor.Text, _editor.CaretOffset);
        var target = direction > 0
            ? _bookmarks.FirstOrDefault(l => l > current, _bookmarks[0])
            : _bookmarks.LastOrDefault(l => l < current, _bookmarks[^1]);
        GoToLine(target);
    }

    private static int LineAt(string text, int offset) =>
        1 + text.AsSpan(0, Math.Clamp(offset, 0, text.Length)).Count('\n');

    /// <summary>Called after every edit: moves the bookmarks with the lines they sit on.</summary>
    private void ShiftBookmarks()
    {
        var old = _bookmarkText;
        var text = _editor.Text;
        _bookmarkText = text;
        if (_bookmarks.Count == 0)
            return;

        var prefix = 0;
        var max = Math.Min(old.Length, text.Length);
        while (prefix < max && old[prefix] == text[prefix])
            prefix++;
        var suffix = 0;
        while (suffix < max - prefix && old[old.Length - 1 - suffix] == text[text.Length - 1 - suffix])
            suffix++;

        var removed = old.AsSpan(prefix, old.Length - prefix - suffix).Count('\n');
        var added = text.AsSpan(prefix, text.Length - prefix - suffix).Count('\n');
        // anchor: the last line that keeps its text. Typing Enter at column 0 pushes the whole line down, so it is not the anchor.
        var anchor = LineAt(old, prefix);
        if (removed == 0 && added > 0 && (prefix == 0 || old[prefix - 1] == '\n') && text[text.Length - suffix - 1] == '\n')
            anchor--;

        var changed = false;
        for (var i = _bookmarks.Count - 1; i >= 0; i--)
        {
            var line = _bookmarks[i];
            if (line <= anchor || (removed == 0 && added == 0))
                continue;
            if (line < anchor + removed)
            {
                // A line that was removed inside the edit: the bookmark survives only while the edit still has a line at that place.
                if (line - anchor <= added)
                    continue;
                _bookmarks.RemoveAt(i);
            }
            else
            {
                _bookmarks[i] = line + added - removed;
            }

            changed = true;
        }

        if (changed)
        {
            _bookmarks.Sort();
            RaiseBookmarksChanged(false);
        }
    }

    private async Task LoadBookmarksAsync(string path, CancellationToken ct)
    {
        _bookmarkText = _editor.Text;
        _bookmarks.Clear();
        if (BookmarkStore is { } store)
        {
            var lineCount = LineAt(_editor.Text, _editor.Text.Length);
            _bookmarks.AddRange((await store.ListAsync(path, ct)).Where(l => l >= 1 && l <= lineCount).Distinct().Order());
        }

        RaiseBookmarksChanged(false);
    }

    private void RaiseBookmarksChanged(bool persist = true)
    {
        _editor.SetBookmarks(_bookmarks);
        BookmarksChanged?.Invoke();
        if (persist)
            PersistBookmarks();
    }

    private void PersistBookmarks()
    {
        if (FilePath is not { } path || BookmarkStore is not { } store)
            return;
        _ = SaveAsync();

        async Task SaveAsync()
        {
            try
            {
                await store.SaveAsync(path, [.. _bookmarks], CancellationToken.None);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Bookmarks are a convenience: a store that cannot be written must not disturb editing.
            }
        }
    }
}
