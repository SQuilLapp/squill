using Squill.Platform.Storage;

namespace Squill.Platform.Files;

/// <summary>Stores the line bookmarks in <c>bookmarks.json</c>.</summary>
public sealed class JsonBookmarkStore : IBookmarkStore, IDisposable
{
    private static readonly StringComparison PathComparison =
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    private readonly JsonFileStore<FileBookmarks> _file;

    /// <summary>Initializes the store.</summary>
    /// <param name="paths">Application paths; the file lives in <see cref="AppPaths.DataDirectory"/>.</param>
    public JsonBookmarkStore(AppPaths paths) =>
        _file = new(paths.Combine("bookmarks.json"), StorageJsonContext.Default.ListFileBookmarks);

    /// <summary>Releases the write lock.</summary>
    public void Dispose() => _file.Dispose();

    /// <inheritdoc/>
    public async Task<IReadOnlyList<int>> ListAsync(string path, CancellationToken ct) =>
        (await _file.ReadAsync(ct)).FirstOrDefault(b => string.Equals(b.Path, path, PathComparison))?.Lines ?? [];

    /// <inheritdoc/>
    public async Task SaveAsync(string path, IReadOnlyList<int> lines, CancellationToken ct) =>
        await _file.UpdateAsync(items =>
        {
            var removed = items.RemoveAll(b => string.Equals(b.Path, path, PathComparison)) > 0;
            if (lines.Count == 0)
                return removed;
            items.Add(new(path, [.. lines]));
            return true;
        }, ct);
}
