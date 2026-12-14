using Squill.Platform;
using Squill.Platform.LocalHistory;
using Squill.Presentation.Palette;
using Squill.Presentation.Tests.Panels;
using Xunit;

namespace Squill.Presentation.Tests.Query;

public sealed class QueryTabLocalHistoryTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"squill-lhv-{Guid.NewGuid():N}");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public QueryTabLocalHistoryTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, true);

    private async Task<(PanelsHost Host, Squill.Presentation.Query.QueryTabViewModel Tab, FileLocalHistoryStore Store)> OpenFileTabAsync()
    {
        var file = Path.Combine(_dir, "s.sql");
        await File.WriteAllTextAsync(file, "select 1;", Ct);
        var store = new FileLocalHistoryStore(new AppPaths(_dir));
        var host = new PanelsHost();
        host.Workspace.LocalHistoryStore = store;
        await host.ConnectAsync();
        await host.Workspace.OpenScriptFileAsync(file, Ct);
        return (host, host.Workspace.ActiveTab!, store);
    }

    [Fact]
    public async Task Save_FileTab_KeepsAVersionPerDistinctText()
    {
        var (_, tab, store) = await OpenFileTabAsync();

        tab.Editor.Text = "select 2;";
        await tab.TrySaveAsync(false, Ct);
        tab.Editor.Text = "select 3;";
        await tab.TrySaveAsync(false, Ct);

        Assert.Equal(2, (await store.ListAsync(tab.HistoryKey, Ct)).Count);
    }

    [Fact]
    public async Task NeedsSnapshot_ScratchWithTextOrDirtyFile_IsTrue()
    {
        var (host, tab, _) = await OpenFileTabAsync();
        Assert.False(tab.NeedsSnapshot);
        tab.Editor.Text = "changed";
        Assert.True(tab.NeedsSnapshot);

        host.Workspace.NewTabCommand.Execute(null);
        Assert.False(host.Workspace.ActiveTab!.NeedsSnapshot);
        host.Workspace.ActiveTab.Editor.Text = "select 9";
        Assert.True(host.Workspace.ActiveTab.NeedsSnapshot);
    }

    [Fact]
    public async Task LocalHistory_PickAVersion_ShowsADiffAndRestoreReplacesTheText()
    {
        var (host, tab, store) = await OpenFileTabAsync();
        await store.SnapshotAsync(tab.HistoryKey, "select 1;", DateTimeOffset.UtcNow.AddMinutes(-5), Ct);
        tab.Editor.Text = "select 2;";
        var registry = PaletteActionRegistry.ForWorkspace(host.Workspace);

        await host.Workspace.ShowLocalHistoryCommand.ExecuteAsync(null);
        var row = Assert.Single(registry.Search(Squill.Presentation.Localization.UiText.Get("localHistory.search")), i => i.Title.Contains("select 1;", StringComparison.Ordinal));
        await row.Run(PaletteRunMode.Default, Ct);

        var diff = Assert.IsType<Squill.Presentation.Panels.GitDiffViewModel>(host.Workspace.ActiveGitDiff);
        Assert.True(diff.CanRestore);
        Assert.Contains("- select 1;", diff.UnifiedText, StringComparison.Ordinal);
        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)diff.RestoreCommand).ExecuteAsync(null);

        Assert.Equal("select 1;", tab.Editor.Text);
        Assert.Empty(host.Workspace.GitDiffs);
        var texts = await Task.WhenAll((await store.ListAsync(tab.HistoryKey, Ct)).Select(v => store.ReadAsync(v, Ct).AsTask()));
        Assert.Contains("select 2;", texts);
    }

    [Fact]
    public async Task LocalHistory_NoVersion_OpensNothing()
    {
        var (host, tab, _) = await OpenFileTabAsync();

        await host.Workspace.ShowLocalHistoryCommand.ExecuteAsync(null);

        Assert.False(host.Workspace.Palette.IsOpen);
        Assert.Equal(Squill.Presentation.Localization.UiText.Get("localHistory.none"), tab.StatusText);
    }
}
