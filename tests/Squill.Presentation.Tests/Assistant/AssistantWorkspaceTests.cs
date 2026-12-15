using Squill.Core;
using Squill.Platform.Assistant;
using Squill.Presentation.Assistant;
using Squill.Presentation.Localization;
using Squill.Presentation.Palette;
using Squill.Presentation.Query;
using Squill.Presentation.Tests.Panels;
using Xunit;

namespace Squill.Presentation.Tests.Assistant;

public sealed class AssistantWorkspaceTests
{
    private static async Task<(PanelsHost Host, AssistantViewModel Assistant)> Connected(bool enabled = true)
    {
        var host = new PanelsHost();
        AssistantViewModel? made = null;
        host.Workspace.AssistantFactory = _ => made = AssistantViewModelTests.Make(enabled: enabled, panel: host.Workspace.AssistantPanel).Vm;
        await host.ConnectAsync();
        return (host, made!);
    }

    [Fact]
    public async Task Toggle_OpensOnTheActiveTab_ThenCloses()
    {
        var (host, assistant) = await Connected();
        Assert.False(host.Workspace.AssistantPanel.IsOpen);
        await host.Workspace.ToggleAssistantCommand.ExecuteAsync(null);
        Assert.True(host.Workspace.AssistantPanel.IsOpen);
        Assert.True(assistant.IsOpen);
        Assert.Equal(AssistantAction.Generate, assistant.Action);
        await host.Workspace.ToggleAssistantCommand.ExecuteAsync(null);
        Assert.False(host.Workspace.AssistantPanel.IsOpen);
    }

    [Fact]
    public async Task Toggle_WithoutAQueryTab_DoesNothing()
    {
        var host = new PanelsHost();
        await host.Workspace.ToggleAssistantCommand.ExecuteAsync(null);
        Assert.False(host.Workspace.AssistantPanel.IsOpen);
    }

    [Fact]
    public async Task Palette_ShowsTheToggleWheneverTheTabHasAnAssistant_AndTheQuickActionsOnlyWhenReady()
    {
        using var _ = UiText.Override(UiLanguage.English);
        var (host, assistant) = await Connected(enabled: false);
        var registry = PaletteActionRegistry.ForWorkspace(host.Workspace);
        bool Enabled(string title) => Assert.Single(registry.Search(""), i => i.Title.StartsWith(title, StringComparison.Ordinal)).IsEnabled;
        var toggle = UiText.Get("palette.action.assistant.toggle");
        Assert.True(Enabled(toggle));
        Assert.Equal("Ctrl+Shift+I", registry.Search("").Single(i => i.Title.StartsWith(toggle, StringComparison.Ordinal)).Shortcut);
        Assert.False(Enabled(UiText.Get("palette.action.assistant.generate")));
        Assert.False(Enabled(UiText.Get("palette.action.assistant.explain")));
        await assistant.RefreshAsync(TestContext.Current.CancellationToken);
        Assert.False(Enabled(UiText.Get("palette.action.assistant.generate")));

        var (readyHost, ready) = await Connected();
        await ready.RefreshAsync(TestContext.Current.CancellationToken);
        var readyRegistry = PaletteActionRegistry.ForWorkspace(readyHost.Workspace);
        Assert.True(readyRegistry.Search("").Single(i => i.Title.StartsWith(UiText.Get("palette.action.assistant.generate"), StringComparison.Ordinal)).IsEnabled);
    }

    [Fact]
    public void ResultViewModel_IsFailureOnlyOnTheFailureResult()
    {
        var host = new PanelsHost();
        Assert.True(ResultViewModel.ForFailure("t", "boom", host.Dialogs).IsFailure);
        Assert.False(ResultViewModel.ForMessage("t", "boom", host.Dialogs).IsFailure);
    }
}
