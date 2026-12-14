namespace Squill.Platform.LocalHistory;

/// <summary>One saved version of a script.</summary>
/// <param name="Key">The file path, or the id of a scratch tab, the version belongs to.</param>
/// <param name="Time">When the snapshot was taken.</param>
/// <param name="Size">Size of the text in UTF-8 bytes.</param>
/// <param name="Id">Opaque handle to read the text back with <see cref="ILocalHistoryStore.ReadAsync"/>.</param>
public sealed record LocalHistoryVersion(string Key, DateTimeOffset Time, long Size, string Id);

/// <summary>Keeps earlier versions of scripts on disk so a change can be undone after a restart.</summary>
public interface ILocalHistoryStore
{
    /// <summary>Stores a version unless the same text is already kept for the key, then drops versions older than 30 days and the oldest ones beyond 200 MB in total.</summary>
    /// <param name="key">The file path, or the id of a scratch tab.</param>
    /// <param name="text">The script text.</param>
    /// <param name="now">The snapshot time.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns><see langword="true"/> when a version was written; <see langword="false"/> when the text was already kept.</returns>
    ValueTask<bool> SnapshotAsync(string key, string text, DateTimeOffset now, CancellationToken ct);

    /// <summary>Lists the versions kept for a key.</summary>
    /// <param name="key">The file path, or the id of a scratch tab.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The versions, newest first.</returns>
    ValueTask<IReadOnlyList<LocalHistoryVersion>> ListAsync(string key, CancellationToken ct);

    /// <summary>Reads the text of a version.</summary>
    /// <param name="version">A version returned by <see cref="ListAsync"/>.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The saved text.</returns>
    /// <exception cref="IOException">The version was pruned or cannot be read.</exception>
    ValueTask<string> ReadAsync(LocalHistoryVersion version, CancellationToken ct);
}
