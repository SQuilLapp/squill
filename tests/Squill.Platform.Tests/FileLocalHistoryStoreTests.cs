using Squill.Platform;
using Squill.Platform.LocalHistory;
using Xunit;

namespace Squill.Platform.Tests;

public sealed class FileLocalHistoryStoreTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"squill-lh-{Guid.NewGuid():N}");

    public FileLocalHistoryStoreTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, true);

    [Fact]
    public async Task Snapshot_SameTextTwice_KeepsOneVersion()
    {
        var ct = TestContext.Current.CancellationToken;
        var store = new FileLocalHistoryStore(new AppPaths(_dir));

        Assert.True(await store.SnapshotAsync("a.sql", "select 1", T0, ct));
        Assert.False(await store.SnapshotAsync("a.sql", "select 1", T0.AddMinutes(1), ct));
        Assert.True(await store.SnapshotAsync("a.sql", "select 2", T0.AddMinutes(2), ct));
        Assert.True(await store.SnapshotAsync("b.sql", "select 1", T0.AddMinutes(3), ct));

        var versions = await store.ListAsync("a.sql", ct);
        Assert.Equal(["select 2", "select 1"], [.. await Task.WhenAll(versions.Select(v => store.ReadAsync(v, ct).AsTask()))]);
        Assert.Single(await store.ListAsync("b.sql", ct));
        Assert.Empty(await store.ListAsync("c.sql", ct));
    }

    [Fact]
    public async Task Snapshot_VersionsOlderThan30Days_ArePruned()
    {
        var ct = TestContext.Current.CancellationToken;
        var store = new FileLocalHistoryStore(new AppPaths(_dir));
        await store.SnapshotAsync("a.sql", "old", T0, ct);
        await store.SnapshotAsync("other.sql", "old too", T0, ct);

        await store.SnapshotAsync("a.sql", "new", T0.AddDays(31), ct);

        var left = await store.ListAsync("a.sql", ct);
        Assert.Equal("new", await store.ReadAsync(Assert.Single(left), ct));
        Assert.Empty(await store.ListAsync("other.sql", ct));
    }

    [Fact]
    public async Task Snapshot_OverTheSizeCap_DropsTheOldestVersions()
    {
        var ct = TestContext.Current.CancellationToken;
        var store = new FileLocalHistoryStore(new AppPaths(_dir), maxBytes: 25);
        await store.SnapshotAsync("a.sql", new string('a', 10), T0, ct);
        await store.SnapshotAsync("a.sql", new string('b', 10), T0.AddMinutes(1), ct);
        await store.SnapshotAsync("b.sql", new string('c', 10), T0.AddMinutes(2), ct);

        Assert.Equal(new string('b', 10), await store.ReadAsync(Assert.Single(await store.ListAsync("a.sql", ct)), ct));
        Assert.Single(await store.ListAsync("b.sql", ct));
    }
}
