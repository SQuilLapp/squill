using Squill.Platform.Files;
using Squill.Presentation.Palette;
using Squill.Presentation.Tests.Panels;
using Xunit;

namespace Squill.Presentation.Tests.Query;

public sealed class QueryTabBookmarkTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<(PanelsHost Host, Squill.Presentation.Query.QueryTabViewModel Tab)> OpenAsync(string text)
    {
        var host = new PanelsHost();
        await host.ConnectAsync();
        host.Workspace.NewTabCommand.Execute(null);
        var tab = host.Workspace.ActiveTab!;
        tab.Editor.Text = text;
        return (host, tab);
    }

    private static void Toggle(Squill.Presentation.Query.QueryTabViewModel tab, int offset)
    {
        tab.Editor.CaretOffset = offset;
        tab.ToggleBookmarkCommand.Execute(null);
    }

    [Fact]
    public async Task Toggle_CaretLine_AddsThenRemovesAndTellsTheEditor()
    {
        var (host, tab) = await OpenAsync("a\nb\nc");

        Toggle(tab, 2);

        Assert.Equal([2], tab.Bookmarks);
        Assert.Equal([2], host.Editors[^1].Bookmarks);
        Toggle(tab, 3);
        Assert.Empty(tab.Bookmarks);
    }

    [Fact]
    public async Task Edit_LinesInsertedAbove_ShiftTheBookmark()
    {
        var (_, tab) = await OpenAsync("a\nb\nc");
        Toggle(tab, 4);

        tab.Editor.Text = "new\na\nb\nc";

        Assert.Equal([4], tab.Bookmarks);
    }

    [Fact]
    public async Task Edit_EnterAtTheStartOfTheLine_PushesTheBookmarkDown()
    {
        var (_, tab) = await OpenAsync("a\nb\nc");
        Toggle(tab, 2);

        tab.Editor.Text = "a\n\nb\nc";

        Assert.Equal([3], tab.Bookmarks);
    }

    [Fact]
    public async Task Edit_TypingInTheBookmarkedLine_KeepsIt()
    {
        var (_, tab) = await OpenAsync("a\nb\nc");
        Toggle(tab, 2);

        tab.Editor.Text = "a\nbbb\nc";

        Assert.Equal([2], tab.Bookmarks);
    }

    [Fact]
    public async Task Edit_LinesRemoved_ShiftTheOnesBelowAndDropTheDeletedOnes()
    {
        var (_, tab) = await OpenAsync("a\nb\nc\nd\ne");
        Toggle(tab, 4);
        Toggle(tab, 8);

        tab.Editor.Text = "a\nd\ne";

        Assert.Equal([3], tab.Bookmarks);
    }

    [Fact]
    public async Task NextAndPrevious_Wrap()
    {
        var (host, tab) = await OpenAsync("a\nb\nc\nd");
        Toggle(tab, 2);
        Toggle(tab, 6);

        tab.Editor.CaretOffset = 0;
        tab.NextBookmarkCommand.Execute(null);
        Assert.Equal(2, tab.Editor.CaretOffset);
        tab.NextBookmarkCommand.Execute(null);
        Assert.Equal(6, tab.Editor.CaretOffset);
        tab.NextBookmarkCommand.Execute(null);
        Assert.Equal(2, tab.Editor.CaretOffset);
        tab.PreviousBookmarkCommand.Execute(null);
        Assert.Equal(6, tab.Editor.CaretOffset);
        Assert.True(host.Editors[^1].FocusCount > 0);
    }

    [Fact]
    public async Task FileTab_BookmarksSurviveReopeningThroughTheStore()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"squill-bm-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            var file = Path.Combine(dir, "s.sql");
            await File.WriteAllTextAsync(file, "a\nb\nc", Ct);
            var store = new MemoryBookmarks();
            var host = new PanelsHost();
            host.Workspace.BookmarkStore = store;
            await host.ConnectAsync();
            await host.Workspace.OpenScriptFileAsync(file, Ct);
            var tab = host.Workspace.ActiveTab!;

            Toggle(tab, 4);
            Assert.Equal([3], store.Saved[file]);
            await host.Workspace.CloseTabCommand.ExecuteAsync(tab);
            await host.Workspace.OpenScriptFileAsync(file, Ct);

            Assert.Equal([3], host.Workspace.ActiveTab!.Bookmarks);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public async Task Palette_Bookmarks_ListedAsRowsThatMoveTheCaret()
    {
        var (host, tab) = await OpenAsync("select 1;\nselect 2;\nselect 3;");
        Toggle(tab, 12);
        var registry = PaletteActionRegistry.ForWorkspace(host.Workspace);

        var row = Assert.Single(registry.Search("select 2"), i => i.Title.Contains("select 2", StringComparison.Ordinal));
        tab.Editor.CaretOffset = 0;
        await row.Run(PaletteRunMode.Default, Ct);

        Assert.Equal(10, tab.Editor.CaretOffset);
        Assert.DoesNotContain(registry.Search(""), i => i.Title.Contains("select 2", StringComparison.Ordinal));
    }

    private sealed class MemoryBookmarks : IBookmarkStore
    {
        public Dictionary<string, int[]> Saved { get; } = [];

        public Task<IReadOnlyList<int>> ListAsync(string path, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<int>>(Saved.TryGetValue(path, out var lines) ? lines : []);

        public Task SaveAsync(string path, IReadOnlyList<int> lines, CancellationToken ct)
        {
            Saved[path] = [.. lines];
            return Task.CompletedTask;
        }
    }
}
