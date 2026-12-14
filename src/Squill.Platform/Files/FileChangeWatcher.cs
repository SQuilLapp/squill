namespace Squill.Platform.Files;

/// <summary>Reports, debounced, when a single file changes on disk.</summary>
public static class FileChangeWatcher
{
    /// <summary>Starts watching a file.</summary>
    /// <param name="path">Path of the file.</param>
    /// <param name="changed">Called on a thread-pool thread once the changes of a burst settled.</param>
    /// <param name="debounce">Quiet time before <paramref name="changed"/> is called; 300 ms when <see langword="null"/>.</param>
    /// <returns>A handle that stops the watch. When the folder cannot be watched (a missing or network folder) the handle does nothing and callers rely on a timestamp check.</returns>
    public static IDisposable Watch(string path, Action changed, TimeSpan? debounce = null)
    {
        ArgumentNullException.ThrowIfNull(changed);
        try
        {
            return new Subscription(path, changed, debounce ?? TimeSpan.FromMilliseconds(300));
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or PlatformNotSupportedException or UnauthorizedAccessException)
        {
            return NoWatch.Instance;
        }
    }

    private sealed class NoWatch : IDisposable
    {
        public static readonly NoWatch Instance = new();

        public void Dispose()
        {
        }
    }

    private sealed class Subscription : IDisposable
    {
        private readonly FileSystemWatcher _watcher;
        private readonly Timer _timer;
        private readonly TimeSpan _debounce;

        public Subscription(string path, Action changed, TimeSpan debounce)
        {
            _debounce = debounce;
            _timer = new Timer(_ => changed(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            _watcher = new FileSystemWatcher(Path.GetDirectoryName(Path.GetFullPath(path))!, Path.GetFileName(path))
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName | NotifyFilters.CreationTime,
            };
            _watcher.Changed += (_, _) => Kick();
            _watcher.Created += (_, _) => Kick();
            _watcher.Renamed += (_, _) => Kick();
            _watcher.EnableRaisingEvents = true;
        }

        private void Kick()
        {
            try
            {
                _timer.Change(_debounce, Timeout.InfiniteTimeSpan);
            }
            catch (ObjectDisposedException)
            {
            }
        }

        public void Dispose()
        {
            _watcher.Dispose();
            _timer.Dispose();
        }
    }
}
