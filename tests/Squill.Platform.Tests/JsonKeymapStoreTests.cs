using Squill.Platform;
using Squill.Platform.Files;
using Xunit;

namespace Squill.Platform.Tests;

public sealed class JsonKeymapStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"squill-km-{Guid.NewGuid():N}");

    public JsonKeymapStoreTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, true);

    [Fact]
    public async Task Save_Overrides_RoundTripsAndReplaces()
    {
        var ct = TestContext.Current.CancellationToken;
        using var store = new JsonKeymapStore(new AppPaths(_dir));
        Assert.Empty(await store.ListAsync(ct));

        await store.SaveAsync([new("query.run", "Ctrl+R"), new("query.format", "Ctrl+Alt+F")], ct);
        Assert.Equal(2, (await store.ListAsync(ct)).Count);
        Assert.True(File.Exists(Path.Combine(_dir, "keymap.json")));

        await store.SaveAsync([new("query.run", "F6")], ct);
        Assert.Equal([new KeymapOverride("query.run", "F6")], await store.ListAsync(ct));
    }
}
