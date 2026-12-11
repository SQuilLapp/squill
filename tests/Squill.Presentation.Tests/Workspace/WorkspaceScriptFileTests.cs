using System.Text;
using Squill.Platform.Files;
using Squill.Presentation.Query;
using Squill.Presentation.Workspace;
using Xunit;

namespace Squill.Presentation.Tests.Workspace;

public sealed class WorkspaceScriptFileTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"squill-files-{Guid.NewGuid():N}");

    public WorkspaceScriptFileTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, true);
        }
        catch (IOException)
        {
        }
    }

    private string PathOf(string name) => Path.Combine(_dir, name);

    [Fact]
    public async Task Read_Utf8BomAndCrLf_NormalizesTextAndKeepsTheEnding()
    {
        var path = PathOf("a.sql");
        await File.WriteAllBytesAsync(path, [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes("select 1;\r\nselect 2;")], TestContext.Current.CancellationToken);

        var file = await ScriptFileIo.ReadAsync(path, TestContext.Current.CancellationToken);

        Assert.Equal("select 1;\nselect 2;", file.Text);
        Assert.Equal("\r\n", file.LineEnding);
    }

    [Fact]
    public async Task Write_CrLf_WritesUtf8WithoutBomAndRoundTrips()
    {
        var path = PathOf("b.sql");

        await ScriptFileIo.WriteAsync(path, "select é;\nx", "\r\n", TestContext.Current.CancellationToken);

        var bytes = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        Assert.NotEqual(0xEF, bytes[0]);
        Assert.Equal("select é;\r\nx", Encoding.UTF8.GetString(bytes));
        var back = await ScriptFileIo.ReadAsync(path, TestContext.Current.CancellationToken);
        Assert.Equal(("select é;\nx", "\r\n"), (back.Text, back.LineEnding));
    }

    [Fact]
    public async Task Read_Utf16Bom_Decodes()
    {
        var path = PathOf("c.sql");
        await File.WriteAllBytesAsync(path, [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes("select 1")], TestContext.Current.CancellationToken);

        Assert.Equal("select 1", (await ScriptFileIo.ReadAsync(path, TestContext.Current.CancellationToken)).Text);
    }

    [Fact]
    public async Task RecentStore_TouchMovesToFrontKeepsTwentyAndForgets()
    {
        using var store = new JsonRecentFilesStore(new Squill.Platform.AppPaths(_dir));
        for (var i = 0; i < 25; i++)
            await store.TouchAsync($"f{i}.sql", DateTimeOffset.UnixEpoch.AddMinutes(i), TestContext.Current.CancellationToken);
        await store.TouchAsync("f10.sql", DateTimeOffset.UnixEpoch.AddHours(1), TestContext.Current.CancellationToken);

        var list = await store.ListAsync(TestContext.Current.CancellationToken);
        Assert.Equal(20, list.Count);
        Assert.Equal("f10.sql", list[0].Path);
        Assert.Single(list, r => r.Path == "f10.sql");

        await store.ForgetAsync("f10.sql", TestContext.Current.CancellationToken);
        Assert.DoesNotContain(await store.ListAsync(TestContext.Current.CancellationToken), r => r.Path == "f10.sql");
    }
}
