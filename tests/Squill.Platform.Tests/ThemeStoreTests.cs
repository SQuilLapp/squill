using Squill.Platform.Settings;
using Xunit;

namespace Squill.Platform.Tests;

public sealed class ThemeStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "squill-themes-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir))
            Directory.Delete(_dir, true);
    }

    [Fact]
    public async Task ListAsync_NoFolder_ReturnsPresets()
    {
        var list = await new ThemeStore(new(_dir)).ListAsync(CancellationToken.None);

        Assert.Equal(4, list.Count);
        Assert.All(list, e => Assert.True(e.IsPreset));
    }

    [Fact]
    public async Task ImportAsync_ValidFile_CopiesAndListsIt()
    {
        var src = Path.Combine(Directory.CreateDirectory(_dir).FullName, "mine.json");
        await File.WriteAllTextAsync(src, """{ "base": "dark", "colors": { "bg-base": "#000000" } }""", TestContext.Current.CancellationToken);
        var store = new ThemeStore(new(Path.Combine(_dir, "data")));

        var name = await store.ImportAsync(src, CancellationToken.None);

        Assert.Equal("mine", name);
        Assert.Equal("dark", (await store.FindAsync("mine", CancellationToken.None))!.Base);
        Assert.False((await store.ListAsync(CancellationToken.None))[^1].IsPreset);
    }

    [Fact]
    public async Task ImportAsync_InvalidFile_ThrowsAndCopiesNothing()
    {
        var src = Path.Combine(Directory.CreateDirectory(_dir).FullName, "bad.json");
        await File.WriteAllTextAsync(src, """{ "colors": { "nope": "#000000" } }""", TestContext.Current.CancellationToken);
        var store = new ThemeStore(new(Path.Combine(_dir, "data")));

        await Assert.ThrowsAsync<InvalidDataException>(() => store.ImportAsync(src, CancellationToken.None));

        Assert.False(Directory.Exists(store.ThemesDirectory));
    }

    [Fact]
    public async Task ListAsync_InvalidUserFile_IsListedWithErrors()
    {
        var store = new ThemeStore(new(_dir));
        Directory.CreateDirectory(store.ThemesDirectory);
        await File.WriteAllTextAsync(Path.Combine(store.ThemesDirectory, "broken.json"), "{", TestContext.Current.CancellationToken);

        var entry = (await store.ListAsync(CancellationToken.None)).Single(e => e.Name == "broken");

        Assert.Null(entry.Result.Theme);
        Assert.Null(await store.FindAsync("broken", CancellationToken.None));
    }

    [Fact]
    public async Task SettingsStore_CustomTheme_RoundTrips()
    {
        using var store = new JsonSettingsStore(new(_dir));

        await store.SaveAsync(AppSettings.Default with { CustomTheme = "accent-blue" }, CancellationToken.None);

        Assert.Equal("accent-blue", (await store.LoadAsync(CancellationToken.None)).CustomTheme);
    }
}
