using System.Security.Cryptography;
using System.Text;

namespace Squill.Platform.LocalHistory;

/// <summary>Stores each version as <c>&lt;data&gt;/local-history/&lt;key hash&gt;/&lt;unix ms&gt;-&lt;content hash&gt;.sql</c>.</summary>
public sealed class FileLocalHistoryStore : ILocalHistoryStore, IDisposable
{
    /// <summary>Versions older than this are deleted.</summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromDays(30);

    /// <summary>Total size cap in bytes; the oldest versions go first.</summary>
    public const long MaxBytes = 200L * 1024 * 1024;

    private readonly string _root;
    private readonly long _maxBytes;
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>Initializes the store.</summary>
    /// <param name="paths">Application paths; the versions live under <see cref="AppPaths.DataDirectory"/>.</param>
    /// <param name="maxBytes">Total size cap, lowered by tests.</param>
    public FileLocalHistoryStore(AppPaths paths, long maxBytes = MaxBytes)
    {
        _root = Path.Combine(paths.DataDirectory, "local-history");
        _maxBytes = maxBytes;
    }

    /// <summary>Releases the write gate.</summary>
    public void Dispose() => _gate.Dispose();

    /// <inheritdoc/>
    public async ValueTask<bool> SnapshotAsync(string key, string text, DateTimeOffset now, CancellationToken ct)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        var hash = Convert.ToHexStringLower(SHA256.HashData(bytes))[..16];
        var dir = KeyDirectory(key);
        await _gate.WaitAsync(ct);
        try
        {
            Directory.CreateDirectory(dir);
            if (Directory.EnumerateFiles(dir, "*-" + hash + ".sql").Any())
                return false;
            await File.WriteAllBytesAsync(Path.Combine(dir, $"{now.ToUnixTimeMilliseconds():D13}-{hash}.sql"), bytes, ct);
            Prune(now);
            return true;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <inheritdoc/>
    public ValueTask<IReadOnlyList<LocalHistoryVersion>> ListAsync(string key, CancellationToken ct)
    {
        var dir = KeyDirectory(key);
        IReadOnlyList<LocalHistoryVersion> versions = !Directory.Exists(dir)
            ? []
            : [.. new DirectoryInfo(dir).EnumerateFiles("*.sql")
                .Select(f => (File: f, Ms: ParseMs(f.Name)))
                .Where(x => x.Ms is not null)
                .OrderByDescending(x => x.Ms)
                .Select(x => new LocalHistoryVersion(key, DateTimeOffset.FromUnixTimeMilliseconds(x.Ms!.Value), x.File.Length, x.File.FullName))];
        return ValueTask.FromResult(versions);
    }

    /// <inheritdoc/>
    public async ValueTask<string> ReadAsync(LocalHistoryVersion version, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(version);
        return await File.ReadAllTextAsync(version.Id, Encoding.UTF8, ct);
    }

    private string KeyDirectory(string key) =>
        Path.Combine(_root, Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key)))[..16]);

    private static long? ParseMs(string name) =>
        name.IndexOf('-') is > 0 and var i && long.TryParse(name.AsSpan(0, i), out var ms) ? ms : null;

    private void Prune(DateTimeOffset now)
    {
        var cutoff = now.Add(-MaxAge).ToUnixTimeMilliseconds();
        var kept = new List<(FileInfo File, long Ms)>();
        foreach (var file in new DirectoryInfo(_root).EnumerateFiles("*.sql", SearchOption.AllDirectories))
        {
            if (ParseMs(file.Name) is not { } ms || ms < cutoff)
            {
                TryDelete(file);
            }
            else
            {
                kept.Add((file, ms));
            }
        }

        var total = kept.Sum(x => x.File.Length);
        // the version just written is the newest, so it is the last one a size prune would reach
        foreach (var (file, _) in kept.OrderBy(x => x.Ms))
        {
            if (total <= _maxBytes)
                break;
            total -= file.Length;
            TryDelete(file);
        }
    }

    private static void TryDelete(FileInfo file)
    {
        try
        {
            file.Delete();
            if (file.Directory is { } dir && !dir.EnumerateFileSystemInfos().Any())
                dir.Delete();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // a locked version is pruned on the next write
        }
    }
}
