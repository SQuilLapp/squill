using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Squill.App.Avalonia.Controls;
using Squill.App.Avalonia.Views;
using Squill.Core;
using Squill.Platform.Storage;
using Squill.Presentation.Editor;
using Squill.Presentation.Query;
using Squill.Presentation.Results;
using Squill.Platform.Assistant;
using Squill.Platform.Secrets;
using Squill.Platform.Settings;
using Squill.Presentation.Assistant;
using Squill.Presentation.Settings;
using Xunit;

namespace Squill.App.Avalonia.Tests;

[Collection("Headless")]
public sealed class AssistantUiTests
{
    private sealed class Store : ISettingsStore
    {
        public AppSettings Current { get; set; } = AppSettings.Default;

        public ValueTask<AppSettings> LoadAsync(CancellationToken ct) => ValueTask.FromResult(Current);

        public ValueTask SaveAsync(AppSettings settings, CancellationToken ct)
        {
            Current = settings;
            return ValueTask.CompletedTask;
        }
    }

    private sealed class NoProvider : IAssistantProvider
    {
        public Task<AssistantReply> CompleteAsync(AssistantRequest request, CancellationToken ct) => throw new InvalidOperationException("nothing must be sent");
    }

    private sealed class Reply(string text) : IAssistantProvider
    {
        public Task<AssistantReply> CompleteAsync(AssistantRequest request, CancellationToken ct) => Task.FromResult(new AssistantReply(text, null, null));
    }

    private sealed class Grid2 : IGridDataSource
    {
        public IReadOnlyList<ColumnInfo> Columns { get; } = [new("id", "int", typeof(int), false, 0)];
        public long RowCount => 3;
        public bool IsComplete => true;
        public bool IsTruncated => false;
        public event EventHandler? Changed { add { } remove { } }
        public object? GetCell(long row, int column) => (int)row;
    }

    private sealed class Slow : IAssistantProvider
    {
        public async Task<AssistantReply> CompleteAsync(AssistantRequest request, CancellationToken ct)
        {
            await Task.Delay(Timeout.Infinite, ct);
            return new AssistantReply("", null, null);
        }
    }

    private sealed class History : IQueryHistoryStore
    {
        public ValueTask AppendAsync(HistoryEntry e, CancellationToken ct) => ValueTask.CompletedTask;

        public ValueTask<IReadOnlyList<HistoryEntry>> ListAsync(int max, CancellationToken ct) => ValueTask.FromResult<IReadOnlyList<HistoryEntry>>([]);

        public ValueTask ClearAsync(CancellationToken ct) => ValueTask.CompletedTask;
    }

    private static AssistantViewModel Vm(bool sampleRows, string reply = "```sql\nselect 1\n```", IAssistantProvider? provider = null, bool enabled = true, AssistantPanelState? panel = null, Func<AssistantFailure?>? failure = null)
    {
        var secrets = new InMemorySecretStore();
        secrets.SetAsync(SecretKeys.AssistantKey(AssistantProviderKind.OpenAiCompatible.ToString()), "k", CancellationToken.None).AsTask().Wait();
        var store = new Store { Current = AppSettings.Default with { Assistant = new AssistantSettings(Enabled: enabled, Model: "m", SendSampleRows: sampleRows) } };
        var profile = new ConnectionProfile(Guid.NewGuid(), "p", DatabaseDialect.PostgreSql, "h", 1, "d", "u", null, null, ConnectionEnvironment.None);
        return new AssistantViewModel(new StubSqlEditor { Text = "select * form t" }, profile, () => new SchemaSnapshot(null, []), store, secrets, _ => provider ?? new Reply(reply),
            failure ?? (() => new AssistantFailure("select * form t", "syntax error")), null, () => new Grid2(), panel);
    }

    private static IEnumerable<T> Parts<T>(Control root) => global::Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(root).OfType<T>();

    private static async Task<(AssistantPanel Panel, Window Window)> ShowAsync(AssistantViewModel vm)
    {
        await vm.RefreshAsync(TestContext.Current.CancellationToken);
        vm.IsOpen = true;
        var panel = new AssistantPanel();
        var window = new Window { Width = 420, Height = 700, Content = panel };
        window.Show();
        panel.Attach(vm);
        await vm.RefreshAsync(TestContext.Current.CancellationToken);
        return (panel, window);
    }

    private static async Task AskAsync(AssistantViewModel vm, string prompt = "list the tables")
    {
        vm.Action = AssistantAction.Generate;
        vm.Prompt = prompt;
        await vm.PrepareAsync(TestContext.Current.CancellationToken);
    }

    private static string Text(string key) => Squill.Presentation.Localization.UiText.Get(key);

    [Fact]
    public async Task FeatureOff_PanelShowsOnlyTheReasonAndSetUp()
    {
        await Headless.Session.Dispatch(async () =>
        {
            var vm = Vm(false, enabled: false);
            var (panel, window) = await ShowAsync(vm);
            Assert.False(vm.IsReady);
            Assert.Contains(Parts<TextBlock>(panel), t => t.Text == vm.DisabledReason && t.IsEffectivelyVisible);
            Assert.Contains(Parts<Button>(panel), b => b.Content as string == Text("assistant.setUp") && b.IsEffectivelyVisible);
            Assert.All(Parts<TextBox>(panel), t => Assert.False(t.IsEffectivelyVisible));
            Assert.All(Parts<Button>(panel).Where(b => b.Content as string == Text("assistant.send")), b => Assert.False(b.IsEffectivelyVisible));
            window.Close();
        }, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Reply_ShowsARightAlignedUserBubble_ASqlBlockWithThreeButtons_AndTheTokenLine()
    {
        await Headless.Session.Dispatch(async () =>
        {
            var vm = Vm(false);
            var (panel, window) = await ShowAsync(vm);
            await AskAsync(vm);
            await vm.SendAsync(TestContext.Current.CancellationToken);
            Assert.Single(Parts<Border>(panel), b => b.HorizontalAlignment == global::Avalonia.Layout.HorizontalAlignment.Right && b.Child is SelectableTextBlock { Text: "list the tables" });
            var labels = Parts<Button>(panel).Select(b => b.Content as string).ToList();
            Assert.Contains(Text("assistant.insert"), labels);
            Assert.Contains(Text("assistant.replace"), labels);
            Assert.Contains(Text("assistant.copy"), labels);
            Assert.Contains(Parts<SelectableTextBlock>(panel), t => t.Text == "select 1");
            Assert.Contains(Parts<TextBlock>(panel), t => t.Text == vm.StatusText && t.IsEffectivelyVisible && vm.StatusText.Length > 0);
            window.Close();
        }, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task PendingReply_ShowsProgress_AndStopGivesTheStoppedLine()
    {
        await Headless.Session.Dispatch(async () =>
        {
            var vm = Vm(false, provider: new Slow());
            var (panel, window) = await ShowAsync(vm);
            await AskAsync(vm);
            var sending = vm.SendAsync(TestContext.Current.CancellationToken);
            Assert.True(vm.IsBusy);
            Assert.Single(Parts<ProgressBar>(panel), p => p.IsIndeterminate);
            var stop = Parts<Button>(panel).Single(b => b.Content as string == Text("editor.stop"));
            Assert.True(stop.IsEffectivelyVisible);
            vm.Cancel();
            await sending;
            Assert.Contains(Parts<SelectableTextBlock>(panel), t => t.Text == Text("assistant.stopped"));
            Assert.Empty(Parts<ProgressBar>(panel));
            window.Close();
        }, TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SampleRowsChip_ShownOnlyWhenAllowed_AndTogglesTheViewModel(bool allowed)
    {
        await Headless.Session.Dispatch(async () =>
        {
            var vm = Vm(allowed);
            var (panel, window) = await ShowAsync(vm);
            var chip = Parts<Button>(panel).Single(b => b.Content is StackPanel s && s.Children.OfType<TextBlock>().Any(t => t.Text == Text("assistant.chip.sampleRows")));
            Assert.Equal(allowed, chip.IsVisible);
            chip.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(allowed, vm.IncludeSampleRows);
            window.Close();
        }, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task FixProposal_HoldsTheTwoPanesAndApplyFix_AndGoesWithTheConversation()
    {
        await Headless.Session.Dispatch(async () =>
        {
            var vm = Vm(false, "```sql\nselect * from t\n```");
            var (panel, window) = await ShowAsync(vm);
            Assert.Empty(Parts<DdlPane>(panel));
            await vm.BeginAsync(AssistantAction.Fix, TestContext.Current.CancellationToken);
            await vm.SendAsync(TestContext.Current.CancellationToken);
            Assert.NotEmpty(vm.Diff);
            var panes = Parts<DdlPane>(panel).ToList();
            Assert.Equal(2, panes.Count);
            Assert.All(panes, p => Assert.Same(vm.Diff, p.Lines));
            Assert.Contains(Parts<Button>(panel), b => b.Content as string == Text("assistant.apply"));
            vm.Clear();
            Assert.Empty(Parts<DdlPane>(panel));
            window.Close();
        }, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Input_CtrlEnterBuildsThePreview_AndEnterAloneIsANewLine()
    {
        await Headless.Session.Dispatch(async () =>
        {
            var vm = Vm(false);
            var (panel, window) = await ShowAsync(vm);
            var input = Parts<TextBox>(panel).Single();
            Assert.True(input.AcceptsReturn);
            Assert.Equal(global::Avalonia.Media.TextWrapping.Wrap, input.TextWrapping);
            Assert.True(AssistantPanel.OwnsFocus(input));
            Assert.False(AssistantPanel.OwnsFocus(new TextBox()));
            input.Text = "list the tables";
            input.Focus();
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            await Task.Delay(50, TestContext.Current.CancellationToken);
            Assert.Null(vm.Preview);
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.Control);
            for (var i = 0; i < 200 && vm.Preview is null; i++)
                await Task.Delay(10, TestContext.Current.CancellationToken);
            Assert.NotNull(vm.Preview);
            Assert.Equal(AssistantAction.Generate, vm.Action);
            window.Close();
        }, TestContext.Current.CancellationToken);
    }

    private static async Task WithTabAsync(AssistantViewModel vm, Func<QueryTabView, QueryTabViewModel, Task> body, Action<QueryTabViewModel>? configure = null)
    {
        var file = Path.Combine(Path.GetTempPath(), $"squill-assistant-{Guid.NewGuid():N}.db");
        var profile = new ConnectionProfile(Guid.NewGuid(), "p", DatabaseDialect.Sqlite, null, null, null, null, file, null);
        await using var connection = await new Squill.Data.Sqlite.SqliteDatabaseProvider().OpenAsync(profile, null, CancellationToken.None);
        var schema = await connection.ReadSchemaAsync(CancellationToken.None);
        var tab = new QueryTabViewModel(new Squill.Presentation.Sessions.ConnectionSession(profile, connection, schema, null), new Squill.App.Avalonia.Editors.AvaloniaSqlEditor { Text = "SELECT * FROM missing;" }, new History(), new Store(), new UiThreadDispatcher(), new Dialogs());
        tab.Assistant = vm;
        configure?.Invoke(tab);
        var view = new QueryTabView { DataContext = tab };
        var window = new Window { Width = 1000, Height = 600, Content = view };
        window.Show();
        try
        {
            await body(view, tab);
        }
        finally
        {
            window.Close();
        }
    }

    [Fact]
    public async Task Toolbar_SparkleShownWhileOff_AndTheDockColumnFollowsOpen()
    {
        await Headless.Session.Dispatch(async () =>
        {
            var panel = new AssistantPanelState();
            var vm = Vm(false, enabled: false, panel: panel);
            await WithTabAsync(vm, (view, _) =>
            {
                var button = view.FindControl<Button>("AssistantButton")!;
                var dock = view.FindControl<Grid>("Dock")!;
                Assert.True(button.IsVisible);
                Assert.False(vm.IsFeatureEnabled);
                Assert.Equal(0, dock.ColumnDefinitions[2].Width.Value);
                Assert.Equal(0, dock.ColumnDefinitions[1].Width.Value);
                button.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                Assert.True(panel.IsOpen);
                Assert.Equal(panel.Width, dock.ColumnDefinitions[2].Width.Value);
                Assert.Equal(5, dock.ColumnDefinitions[1].Width.Value);
                panel.IsOpen = false;
                Assert.Equal(0, dock.ColumnDefinitions[2].Width.Value);
                return Task.CompletedTask;
            });
        }, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task FixWithAi_ShownOnAFailedStatementWhileReady_AndBuildsTheFixPreview()
    {
        await Headless.Session.Dispatch(async () =>
        {
            QueryTabViewModel? owner = null;
            var vm = Vm(false, panel: new AssistantPanelState(), failure: () => owner?.LastFailure is { } f ? new AssistantFailure(f.Sql, f.Error) : null);
            await WithTabAsync(vm, async (view, tab) =>
            {
                await vm.RefreshAsync(TestContext.Current.CancellationToken);
                await tab.RunCommand.ExecuteAsync(null);
                var fix = view.FindControl<Button>("FixWithAiButton")!;
                Assert.True(tab.SelectedResult?.IsFailure);
                Assert.True(fix.IsVisible);
                fix.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                for (var i = 0; i < 300 && vm.Preview is null; i++)
                    await Task.Delay(10, TestContext.Current.CancellationToken);
                Assert.Equal(AssistantAction.Fix, vm.Action);
                Assert.NotNull(vm.Preview);
            }, t => owner = t);
        }, TestContext.Current.CancellationToken);
    }

    private static AssistantPayloadPreview Preview() =>
        new AssistantSettingsViewModel(new Store(), new InMemorySecretStore(), _ => new NoProvider()).PrepareTest();

    [Fact]
    public async Task PreviewWindow_EnterCancels_AndOnlySendButtonSends()
    {
        await Headless.Session.Dispatch(async () =>
        {
            var owner = new Window();
            owner.Show();
            var preview = Preview();

            var enter = AssistantPreviewWindow.ShowAsync(owner, preview);
            var window = owner.OwnedWindows.OfType<AssistantPreviewWindow>().Single();
            var payload = window.FindControl<TextBox>("PayloadBox")!;
            Assert.Equal(preview.Text, payload.Text);
            Assert.True(payload.IsReadOnly);
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Assert.False(await enter);

            var send = AssistantPreviewWindow.ShowAsync(owner, preview);
            window = owner.OwnedWindows.OfType<AssistantPreviewWindow>().Single();
            var button = window.GetVisualDescendantButton(UiSendText());
            button.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.True(await send);
            owner.Close();
            await Task.CompletedTask;
        }, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task SettingsPage_SwitchStoresTheAssistantBlock_AndKeepsOtherSettings()
    {
        await Headless.Session.Dispatch(async () =>
        {
            var store = new Store { Current = AppSettings.Default with { EditorFontSize = 17 } };
            var vm = new AssistantSettingsViewModel(store, new InMemorySecretStore(), _ => new NoProvider());
            var window = new SettingsWindow { Assistant = vm };
            window.Show();
            var toggle = window.FindControl<ToggleSwitch>("AssistantEnabled")!;
            Assert.True(window.FindControl<Control>("PageAssistant")!.IsEnabled);
            for (var i = 0; i < 100 && vm.Settings.Equals(AssistantSettings.Default) && toggle.IsChecked != false; i++)
                await Task.Delay(10);
            toggle.IsChecked = true;
            for (var i = 0; i < 200 && store.Current.Assistant?.Enabled != true; i++)
                await Task.Delay(10);
            Assert.True(store.Current.Assistant!.Enabled);
            Assert.Equal(17, store.Current.EditorFontSize);
            window.Close();
        }, TestContext.Current.CancellationToken);
    }

    private static string UiSendText() => Squill.Presentation.Localization.UiText.Get("assistant.send");
}

internal static class AssistantUiTestExtensions
{
    public static Button GetVisualDescendantButton(this Window window, string content) =>
        global::Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(window).OfType<Button>().Single(b => b.Content as string == content);
}
