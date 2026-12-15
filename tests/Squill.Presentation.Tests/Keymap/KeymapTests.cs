using Squill.Platform.Files;
using Squill.Presentation.Keymap;
using Squill.Presentation.Localization;
using Xunit;

namespace Squill.Presentation.Tests.Keymap;

public sealed class KeymapTests
{
    private sealed class MemoryStore : IKeymapStore
    {
        public List<KeymapOverride> Items { get; set; } = [];

        public Task<IReadOnlyList<KeymapOverride>> ListAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<KeymapOverride>>(Items);

        public Task SaveAsync(IReadOnlyList<KeymapOverride> entries, CancellationToken ct)
        {
            Items = [.. entries];
            return Task.CompletedTask;
        }
    }

    private static KeyGesture G(string text) => KeyGesture.TryParse(text, out var g) ? g : throw new InvalidOperationException(text);

    [Theory]
    [InlineData("Ctrl+Shift+F", "Ctrl+Shift+F")]
    [InlineData("shift+ctrl+f", "Ctrl+Shift+F")]
    [InlineData("Ctrl+,", "Ctrl+,")]
    [InlineData("f11", "F11")]
    [InlineData("Ctrl+Alt+C", "Ctrl+Alt+C")]
    [InlineData("Cmd+Option+insert", "Alt+Meta+Insert")]
    public void Parse_Text_RoundTripsToCanonicalForm(string text, string canonical) =>
        Assert.Equal(canonical, G(text).ToString());

    [Theory]
    [InlineData("")]
    [InlineData("Ctrl+")]
    [InlineData("Hyper+K")]
    [InlineData("Ctrl+Ctrl+K")]
    public void Parse_Invalid_Fails(string text) => Assert.False(KeyGesture.TryParse(text, out _));

    [Fact]
    public void Display_OnMac_UsesCmdAndOption()
    {
        Assert.Equal("Cmd+Option+C", G("Ctrl+Alt+C").Display(macOS: true));
        Assert.Equal("Ctrl+Alt+C", G("Ctrl+Alt+C").Display(macOS: false));
    }

    [Fact]
    public void Defaults_EqualTheKeysBoundToday()
    {
        var service = new KeymapService(new MemoryStore());
        var expected = new Dictionary<string, string>
        {
            ["workspace.newTab"] = "Ctrl+T", ["workspace.closeTab"] = "Ctrl+W", ["palette.open"] = "Ctrl+K", ["app.settings"] = "Ctrl+,", ["workspace.toggleProperties"] = "Ctrl+Alt+P", ["assistant.toggle"] = "Ctrl+Shift+I",
            ["script.open"] = "Ctrl+O", ["script.save"] = "Ctrl+S", ["script.saveAs"] = "Ctrl+Shift+S",
            ["query.run"] = "Ctrl+Enter", ["query.runAlt"] = "F5", ["query.runAll"] = "Ctrl+Shift+Enter", ["query.cancel"] = "Escape",
            ["query.format"] = "Ctrl+Shift+F", ["query.explain"] = "Ctrl+E", ["query.analyze"] = "Ctrl+Shift+E",
            ["query.commit"] = "Ctrl+Alt+C", ["query.rollback"] = "Ctrl+Alt+Z",
            ["query.toggleBookmark"] = "F11", ["query.bookmarks"] = "Shift+F11",
            ["grid.find"] = "Ctrl+F", ["grid.followForeignKey"] = "Ctrl+B", ["designer.addColumn"] = "Ctrl+Insert", ["connections.test"] = "Ctrl+Enter",
            ["query.goToDefinition"] = "F12", ["query.findUsages"] = "Shift+F12", ["query.findUsagesAlt"] = "Alt+F7",
            ["query.goToDefinitionInDesigner"] = "Ctrl+Shift+B", ["query.rename"] = "Shift+F6",
            ["grid.copyAgain"] = "Ctrl+Shift+C", ["grid.editCell"] = "F2", ["grid.clearCells"] = "Delete", ["grid.deleteRows"] = "Ctrl+Delete",
            ["grid.addRow"] = "Ctrl+Insert", ["grid.addRowAlt"] = "Ctrl+Shift+N",
            ["designer.renameColumn"] = "Shift+F6", ["designer.editName"] = "F2", ["designer.moveColumnUp"] = "Alt+Up", ["designer.moveColumnDown"] = "Alt+Down",
            ["schema.nextDifference"] = "F7", ["schema.previousDifference"] = "Shift+F7",
            ["monitor.pause"] = "P", ["monitor.terminate"] = "Delete", ["explorer.dropTables"] = "Delete",
        };
        Assert.Equal(expected.Count, KeymapService.Defaults.Count);
        foreach (var (id, text) in expected)
            Assert.Equal(text, service.Display(id));
        Assert.Empty(service.Conflicts());
        Assert.All(KeymapService.Defaults, a => Assert.NotEqual(a.TitleKey, UiText.Get(a.TitleKey)));
    }

    [Fact]
    public async Task Override_SavedAndLoadedByANewService()
    {
        var store = new MemoryStore();
        var ct = TestContext.Current.CancellationToken;
        Assert.True(await new KeymapService(store).SetAsync("query.run", G("Ctrl+R"), ct));

        var other = new KeymapService(store);
        await other.LoadAsync(ct);
        Assert.Equal("Ctrl+R", other.Display("query.run"));
        Assert.True(other.IsCustom("query.run"));
        Assert.True(other.Matches("query.run", G("Ctrl+R"), KeymapScope.Editor));
        Assert.False(other.Matches("query.run", G("Ctrl+R"), KeymapScope.Grid));
        Assert.False(other.Matches("query.run", G("Ctrl+Enter"), KeymapScope.Editor));

        await other.ResetAsync("query.run", ct);
        Assert.Empty(store.Items);
        Assert.Equal("Ctrl+Enter", other.Display("query.run"));
    }

    [Fact]
    public async Task Load_IgnoresUnknownBadAndReservedEntries()
    {
        var store = new MemoryStore { Items = [new("nope", "Ctrl+R"), new("query.run", "???+"), new("query.format", "Ctrl+C")] };
        var service = new KeymapService(store);
        await service.LoadAsync(TestContext.Current.CancellationToken);
        Assert.Equal("Ctrl+Enter", service.Display("query.run"));
        Assert.Equal("Ctrl+Shift+F", service.Display("query.format"));
    }

    [Theory]
    [InlineData("Ctrl+C")]
    [InlineData("Ctrl+V")]
    [InlineData("Ctrl+Z")]
    [InlineData("Escape")]
    [InlineData("Enter")]
    public async Task Set_ReservedGesture_IsRefused(string text)
    {
        var store = new MemoryStore();
        Assert.False(await new KeymapService(store).SetAsync("query.run", G(text), TestContext.Current.CancellationToken));
        Assert.Empty(store.Items);
    }

    [Fact]
    public async Task Conflicts_SameGestureSameScope_AreReportedButNotAcrossScopes()
    {
        var service = new KeymapService(new MemoryStore());
        var ct = TestContext.Current.CancellationToken;
        await service.SetAsync("query.format", G("Ctrl+E"), ct);
        var conflict = Assert.Single(service.Conflicts());
        Assert.Equal(KeymapScope.Editor, conflict.Scope);
        Assert.Equal(["query.explain", "query.format"], conflict.ActionIds.Order().ToArray());

        // Ctrl+B in the grid does not clash with an editor action.
        await service.ResetAllAsync(ct);
        await service.SetAsync("query.format", G("Ctrl+B"), ct);
        Assert.Empty(service.Conflicts());
    }

    [Fact]
    public async Task ViewModel_RecordFilterAndResets()
    {
        var service = new KeymapService(new MemoryStore());
        var vm = new KeymapViewModel(service) { CaptureGesture = _ => Task.FromResult<KeyGesture?>(G("Ctrl+E")) };
        var ct = TestContext.Current.CancellationToken;
        vm.Refresh();
        Assert.Equal(KeymapService.Defaults.Count, vm.Rows.Count);

        await vm.RecordCommand.ExecuteAsync(vm.Rows.First(r => r.ActionId == "query.format"));
        var format = vm.Rows.First(r => r.ActionId == "query.format");
        Assert.True(format.IsCustom);
        Assert.True(format.HasConflict);
        Assert.True(vm.Rows.First(r => r.ActionId == "query.explain").HasConflict);

        vm.CaptureGesture = _ => Task.FromResult<KeyGesture?>(G("Ctrl+V"));
        await vm.RecordCommand.ExecuteAsync(vm.Rows.First(r => r.ActionId == "query.run"));
        Assert.True(vm.ReservedRejected);

        await vm.ResetCommand.ExecuteAsync(vm.Rows.First(r => r.ActionId == "query.format"));
        Assert.DoesNotContain(vm.Rows, r => r.HasConflict);

        await service.SetAsync("query.run", G("Ctrl+R"), ct);
        vm.Filter = "ctrl+r";
        Assert.Equal("query.run", Assert.Single(vm.Rows).ActionId);
        await vm.ResetAllCommand.ExecuteAsync(null);
        Assert.False(service.IsCustom("query.run"));
    }
}
