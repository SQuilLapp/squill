using Squill.Platform;
using Squill.Platform.Files;
using Xunit;

namespace Squill.Platform.Tests;

public sealed class JsonBookmarkStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"squill-bm-{Guid.NewGuid():N}");

    public JsonBookmarkStoreTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, true);

    [Fact]
    public async Task Save_Lines_RoundTripsPerFileAndEmptyRemoves()
    {
        var ct = TestContext.Current.CancellationToken;
        using var store = new JsonBookmarkStore(new AppPaths(_dir));

        await store.SaveAsync("a.sql", [3, 9], ct);
        await store.SaveAsync("b.sql", [1], ct);
        await store.SaveAsync("a.sql", [4], ct);

        Assert.Equal([4], await store.ListAsync("a.sql", ct));
        Assert.Equal([1], await store.ListAsync("b.sql", ct));
        await store.SaveAsync("b.sql", [], ct);
        Assert.Empty(await store.ListAsync("b.sql", ct));
        Assert.Empty(await store.ListAsync("unknown.sql", ct));
    }
}
