namespace Squill.Platform.Files;

/// <summary>The bookmarked lines of one script file.</summary>
/// <param name="Path">Full path of the file.</param>
/// <param name="Lines">The 1-based line numbers, ascending.</param>
public sealed record FileBookmarks(string Path, List<int> Lines);

/// <summary>Remembers the line bookmarks of script files between sessions.</summary>
public interface IBookmarkStore
{
    /// <summary>Reads the bookmarks of a file.</summary>
    /// <param name="path">Full path of the file.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The 1-based lines, ascending; empty when none are stored.</returns>
    Task<IReadOnlyList<int>> ListAsync(string path, CancellationToken ct);

    /// <summary>Replaces the bookmarks of a file; an empty list removes the entry.</summary>
    /// <param name="path">Full path of the file.</param>
    /// <param name="lines">The 1-based lines.</param>
    /// <param name="ct">Cancellation token.</param>
    Task SaveAsync(string path, IReadOnlyList<int> lines, CancellationToken ct);
}
