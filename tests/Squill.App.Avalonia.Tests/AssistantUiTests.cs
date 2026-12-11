using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Squill.App.Avalonia.Controls;
using Squill.App.Avalonia.Views;
using Squill.Core;
using Squill.Presentation.Editor;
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

    private static AssistantViewModel Vm(bool sampleRows, string reply = "```sql\nselect 1\n```")
    {
        var secrets = new InMemorySecretStore();
        secrets.SetAsync(SecretKeys.AssistantKey(AssistantProviderKind.OpenAiCompatible.ToString()), "k", CancellationToken.None).AsTask().Wait();
        var store = new Store { Current = AppSettings.Default with { Assistant = new AssistantSettings(Enabled: true, Model: "m", SendSampleRows: sampleRows) } };
        var profile = new ConnectionProfile(Guid.NewGuid(), "p", DatabaseDialect.PostgreSql, "h", 1, "d", "u", null, null, ConnectionEnvironment.None);
        return new AssistantViewModel(new StubSqlEditor { Text = "select * form t" }, profile, () => new SchemaSnapshot(null, []), store, secrets, _ => new Reply(reply),
            () => new AssistantFailure("select * form t", "syntax error"), null, () => new Grid2());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SampleRowsCheckBox_ShownOnlyWhenAllowed_AndTogglesTheViewModel(bool allowed)
    {
        await Headless.Session.Dispatch(async () =>
        {
            var vm = Vm(allowed);
            await vm.RefreshAsync(TestContext.Current.CancellationToken);
            vm.IsOpen = true;
            var panel = new AssistantPanel();
            panel.Attach(vm);
            var box = global::Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(panel).OfType<CheckBox>().Single();
            Assert.Equal(allowed, box.IsVisible);
            box.IsChecked = true;
            Assert.Equal(allowed, vm.IncludeSampleRows);
            await Task.CompletedTask;
        }, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task FixDiff_ShowsTwoPanesWithTheDiffRows_AndHidesThemWhenEmpty()
    {
        await Headless.Session.Dispatch(async () =>
        {
            var vm = Vm(false, "```sql\nselect * from t\n```");
            var panel = new AssistantPanel();
            panel.Attach(vm);
            Assert.Empty(global::Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(panel).OfType<DdlPane>());
            await vm.BeginAsync(AssistantAction.Fix, TestContext.Current.CancellationToken);
            await vm.SendAsync(TestContext.Current.CancellationToken);
            Assert.NotEmpty(vm.Diff);
            var panes = global::Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(panel).OfType<DdlPane>().ToList();
            Assert.Equal(2, panes.Count);
            Assert.All(panes, p => Assert.Same(vm.Diff, p.Lines));
            vm.Clear();
            Assert.All(panes, p => Assert.False(((Control)p.Parent!).IsVisible));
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
