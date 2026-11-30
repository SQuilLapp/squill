using Squill.Platform.Storage;

namespace Squill.Platform.Files;

/// <summary>Stores the recent script files in <c>recent-files.json</c>.</summary>
public sealed class JsonRecentFilesStore : IRecentFilesStore, IDisposable
{
    private const int MaxEntries = 20;

    private static readonly StringComparison PathComparison =
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    private readonly JsonFileStore<RecentFile> _file;

    /// <summary>Initializes the store.</summary>
    /// <param name="paths">Application paths; the file lives in <see cref="AppPaths.DataDirectory"/>.</param>
    public JsonRecentFilesStore(AppPaths paths) =>
        _file = new(paths.Combine("recent-files.json"), StorageJsonContext.Default.ListRecentFile);

    /// <summary>Releases the write lock.</summary>
    public void Dispose() => _file.Dispose();

    /// <inheritdoc/>
    public async Task<IReadOnlyList<RecentFile>> ListAsync(CancellationToken ct) =>
        [.. (await _file.ReadAsync(ct)).OrderByDescending(r => r.LastOpened).Take(MaxEntries)];

    /// <inheritdoc/>
    public async Task TouchAsync(string path, DateTimeOffset openedAt, CancellationToken ct) =>
        await _file.UpdateAsync(items =>
        {
            items.RemoveAll(r => string.Equals(r.Path, path, PathComparison));
            items.Add(new(path, openedAt));
            items.Sort((a, b) => b.LastOpened.CompareTo(a.LastOpened));
            if (items.Count > MaxEntries)
                items.RemoveRange(MaxEntries, items.Count - MaxEntries);
            return true;
        }, ct);

    /// <inheritdoc/>
    public async Task ForgetAsync(string path, CancellationToken ct) =>
        await _file.UpdateAsync(items => items.RemoveAll(r => string.Equals(r.Path, path, PathComparison)) > 0, ct);
}
