using Squill.Platform.Storage;

namespace Squill.Platform.Files;

/// <summary>Stores the shortcut overrides in <c>keymap.json</c>.</summary>
public sealed class JsonKeymapStore : IKeymapStore, IDisposable
{
    private readonly JsonFileStore<KeymapOverride> _file;

    /// <summary>Initializes the store.</summary>
    /// <param name="paths">Application paths; the file lives in <see cref="AppPaths.DataDirectory"/>.</param>
    public JsonKeymapStore(AppPaths paths) =>
        _file = new(paths.Combine("keymap.json"), StorageJsonContext.Default.ListKeymapOverride);

    /// <summary>Releases the write lock.</summary>
    public void Dispose() => _file.Dispose();

    /// <inheritdoc/>
    public async Task<IReadOnlyList<KeymapOverride>> ListAsync(CancellationToken ct) => await _file.ReadAsync(ct);

    /// <inheritdoc/>
    public async Task SaveAsync(IReadOnlyList<KeymapOverride> entries, CancellationToken ct) =>
        await _file.UpdateAsync(items =>
        {
            items.Clear();
            items.AddRange(entries);
            return true;
        }, ct);
}
