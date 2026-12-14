namespace Squill.Platform.Files;

/// <summary>A script file that was opened or saved recently.</summary>
/// <param name="Path">Full path of the file.</param>
/// <param name="LastOpened">When the file was last opened or saved.</param>
public sealed record RecentFile(string Path, DateTimeOffset LastOpened);

/// <summary>Remembers the script files opened or saved last.</summary>
public interface IRecentFilesStore
{
    /// <summary>Lists the recent files.</summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>At most 20 entries, newest first; empty when nothing is stored or the file is unreadable.</returns>
    Task<IReadOnlyList<RecentFile>> ListAsync(CancellationToken ct);

    /// <summary>Moves a file to the front, replacing its previous entry and dropping the oldest beyond 20.</summary>
    /// <param name="path">Full path of the file.</param>
    /// <param name="openedAt">Time the file was opened or saved.</param>
    /// <param name="ct">Cancellation token.</param>
    Task TouchAsync(string path, DateTimeOffset openedAt, CancellationToken ct);

    /// <summary>Removes a file from the list; an unknown path is a no-op.</summary>
    /// <param name="path">Full path of the file.</param>
    /// <param name="ct">Cancellation token.</param>
    Task ForgetAsync(string path, CancellationToken ct);
}
