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

    private static AssistantViewModel Vm(bool sampleRows, string reply = "```sql\nselect 1\n```", IAssistantProvider? provider = null, bool enabled = true, AssistantPanelState? panel = null, Func<AssistantFailure?>? failure = null, StubSqlEditor? editor = null)
    {
        var secrets = new InMemorySecretStore();
        secrets.SetAsync(SecretKeys.AssistantKey(AssistantProviderKind.OpenAiCompatible.ToString()), "k", CancellationToken.None).AsTask().Wait();
        var store = new Store { Current = AppSettings.Default with { Assistant = new AssistantSettings(Enabled: enabled, Model: "m", SendSampleRows: sampleRows) } };
        var profile = new ConnectionProfile(Guid.NewGuid(), "p", DatabaseDialect.PostgreSql, "h", 1, "d", "u", null, null, ConnectionEnvironment.None);
        return new AssistantViewModel(editor ?? new StubSqlEditor { Text = "select * form t" }, profile, () => new SchemaSnapshot(null, []), store, secrets, _ => provider ?? new Reply(reply),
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
    public async Task FixProposal_HoldsTheSqlAndReview_NoPanes_AndGoesWithTheConversation()
    {
        await Headless.Session.Dispatch(async () =>
        {
            var vm = Vm(false, "```sql\nselect * from t\n```");
            var (panel, window) = await ShowAsync(vm);
            await vm.BeginAsync(AssistantAction.Fix, TestContext.Current.CancellationToken);
            await vm.SendAsync(TestContext.Current.CancellationToken);
            Assert.NotEmpty(vm.Diff);
            Assert.Empty(Parts<DdlPane>(panel));
            Assert.Contains(Parts<Button>(panel), b => b.Content as string == Text("assistant.review"));
            Assert.DoesNotContain(Parts<Button>(panel), b => b.Content as string == Text("assistant.apply"));
            vm.Clear();
            Assert.DoesNotContain(Parts<Button>(panel), b => b.Content as string == Text("assistant.review"));
            window.Close();
        }, TestContext.Current.CancellationToken);
    }

    private static void Click(Button button) => button.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));

    [Fact]
    public async Task ReviewWindow_HoldsTwoPanes_FailedIsRemovedAndFixAdded_AndApplyFixReplacesTheStatement()
    {
        await Headless.Session.Dispatch(async () =>
        {
            var editor = new StubSqlEditor { Text = "select * form t" };
            var vm = Vm(false, "```sql\nselect * from t\n```", editor: editor);
            await vm.BeginAsync(AssistantAction.Fix, TestContext.Current.CancellationToken);
            await vm.SendAsync(TestContext.Current.CancellationToken);
            var owner = new Window();
            owner.Show();
            var review = AssistantReviewWindow.ShowAsync(owner, vm, vm.FixProposal!);
            var window = owner.OwnedWindows.OfType<AssistantReviewWindow>().Single();
            Assert.Equal(2, Parts<DdlPane>(window).Count());
            var row = AssistantReviewWindow.Reversed(vm.Diff).First(l => l.Mark != global::Squill.Presentation.Compare.LineMark.Same);
            var failed = global::Squill.Presentation.Compare.CompareFormat.Row(row, sourceSide: false);
            var fix = global::Squill.Presentation.Compare.CompareFormat.Row(row, sourceSide: true);
            Assert.Equal("select * form t", failed.Text);
            Assert.Equal(global::Squill.Presentation.Compare.DdlRowKind.Removed, failed.Kind);
            Assert.Equal("select * from t", fix.Text);
            Assert.Equal(global::Squill.Presentation.Compare.DdlRowKind.Added, fix.Kind);
            Click(window.GetVisualDescendantButton(Text("assistant.apply")));
            Assert.True(await review);
            Assert.Equal("select * from t", editor.Text);

            vm.Clear();
            editor.Text = "select * form t";
            await vm.BeginAsync(AssistantAction.Fix, TestContext.Current.CancellationToken);
            await vm.SendAsync(TestContext.Current.CancellationToken);
            var cancel = AssistantReviewWindow.ShowAsync(owner, vm, vm.FixProposal!);
            window = owner.OwnedWindows.OfType<AssistantReviewWindow>().Single();
            Click(window.GetVisualDescendantButton(Text("dialog.cancel")));
            Assert.False(await cancel);
            Assert.Equal("select * form t", editor.Text);
            owner.Close();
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

    private static AssistantPayloadPreview Preview(ConnectionEnvironment environment = ConnectionEnvironment.None)
    {
        var settings = new AssistantSettings(Enabled: true, Model: "m");
        var input = new AssistantContextInput("Reply with the single word: ok", "", "", "", [], new SchemaSnapshot(null, []), environment, false);
        return AssistantContextBuilder.Build(input, settings);
    }

    [Fact]
    public async Task PreviewWindow_ShowsOneExpanderPerSection_WarningFirstOnProduction_EnterCancels_AndOnlySendSends()
    {
        await Headless.Session.Dispatch(async () =>
        {
            var owner = new Window();
            owner.Show();
            var preview = Preview();
            var model = new AssistantPreviewViewModel(preview);

            var enter = AssistantPreviewWindow.ShowAsync(owner, preview);
            var window = owner.OwnedWindows.OfType<AssistantPreviewWindow>().Single();
            Assert.Equal(model.Sections.Select(x => x.Title), Parts<Expander>(window).Select(x => x.Header as string));
            Assert.Equal(model.Sections.Select(x => x.Text), Parts<Expander>(window).Select(x => ((TextBox)x.Content!).Text));
            Assert.All(Parts<Expander>(window), x => Assert.True(((TextBox)x.Content!).IsReadOnly));
            Assert.Contains(Parts<TextBlock>(window), t => t.Text == model.SummaryText);
            Assert.DoesNotContain(Parts<TextBlock>(window), t => t.Text == Text("assistant.preview.production"));
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Assert.False(await enter);

            var prod = AssistantPreviewWindow.ShowAsync(owner, Preview(ConnectionEnvironment.Production));
            window = owner.OwnedWindows.OfType<AssistantPreviewWindow>().Single();
            Assert.Equal(Text("assistant.preview.production"), Parts<TextBlock>(window).First().Text);
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Assert.False(await prod);

            var send = AssistantPreviewWindow.ShowAsync(owner, preview);
            window = owner.OwnedWindows.OfType<AssistantPreviewWindow>().Single();
            Click(window.GetVisualDescendantButton(UiSendText()));
            Assert.True(await send);
            owner.Close();
        }, TestContext.Current.CancellationToken);
    }

    private static async Task<(SettingsWindow Window, AssistantSettingsViewModel Vm, Store Store)> OpenSettingsAsync(AssistantSettings? assistant = null, bool key = false, Func<string, string?>? find = null)
    {
        var store = new Store { Current = AppSettings.Default with { EditorFontSize = 17, Assistant = assistant } };
        var secrets = new InMemorySecretStore();
        if (key)
            await secrets.SetAsync(SecretKeys.AssistantKey(AssistantProviderKind.OpenAiCompatible.ToString()), "k", CancellationToken.None);
        var vm = new AssistantSettingsViewModel(store, secrets, _ => new NoProvider(), find);
        var window = new SettingsWindow { Assistant = vm };
        window.Show();
        for (var i = 0; i < 200 && window.FindControl<TextBlock>("AssistantStatus")!.Text is not { Length: > 0 }; i++)
            await Task.Delay(10);
        return (window, vm, store);
    }

    private static async Task<T> WaitForAsync<T>(Func<T?> find)
        where T : class
    {
        for (var i = 0; i < 300; i++)
        {
            if (find() is { } found)
                return found;
            await Task.Delay(10);
        }

        throw new TimeoutException();
    }

    [Fact]
    public async Task SettingsPage_TurnOnNeedsAModel_ConsentCancelKeepsItOff_TurnOnStores_TurnOffKeepsTheProvider()
    {
        await Headless.Session.Dispatch(async () =>
        {
            var (window, vm, store) = await OpenSettingsAsync(new AssistantSettings(Model: "", BaseUrl: "http://localhost:11434/v1"));
            var toggle = window.FindControl<Button>("AssistantToggle")!;
            var error = window.FindControl<TextBlock>("AssistantError")!;
            Assert.Equal(Text("assistant.settings.turnOn"), toggle.Content);
            Click(toggle);
            await WaitForAsync(() => error.IsVisible ? error : null);
            Assert.Equal(Text("assistant.settings.needModel"), error.Text);
            Assert.NotEqual(true, store.Current.Assistant?.Enabled);

            window.FindControl<TextBox>("AssistantModel")!.Text = "llama";
            Click(toggle);
            var consent = await WaitForAsync(() => window.OwnedWindows.OfType<AssistantConsentWindow>().SingleOrDefault());
            Click(consent.GetVisualDescendantButton(Text("dialog.cancel")));
            await WaitForAsync(() => window.OwnedWindows.Count == 0 ? window : null);
            Assert.False(vm.IsEnabled);
            Assert.False(store.Current.Assistant!.Enabled);

            Click(toggle);
            consent = await WaitForAsync(() => window.OwnedWindows.OfType<AssistantConsentWindow>().SingleOrDefault());
            Click(consent.GetVisualDescendantButton(Text("assistant.settings.turnOn")));
            await WaitForAsync(() => store.Current.Assistant?.Enabled == true ? store : null);
            Assert.Equal(17, store.Current.EditorFontSize);
            await WaitForAsync(() => Equals(toggle.Content, Text("assistant.settings.turnOff")) ? toggle : null);

            Click(toggle);
            await WaitForAsync(() => store.Current.Assistant?.Enabled == false ? store : null);
            Assert.Equal("llama", store.Current.Assistant!.Model);
            window.Close();
        }, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task SettingsPage_LocalPresetHidesTheKeyRow_ARemoteOneShowsIt_AndCustomStaysSelected()
    {
        await Headless.Session.Dispatch(async () =>
        {
            var (window, vm, _) = await OpenSettingsAsync(new AssistantSettings(Model: "m"));
            var row = window.FindControl<Control>("AssistantKeyRow")!;
            var combo = window.FindControl<ComboBox>("AssistantProviderBox")!;
            var presets = AssistantSettingsViewModel.Presets;
            Assert.True(row.IsVisible);
            combo.SelectedIndex = presets.ToList().FindIndex(p => p.Name == "Ollama");
            await WaitForAsync(() => !row.IsVisible ? row : null);
            Assert.Equal("Ollama", vm.SelectedPreset.Name);
            combo.SelectedIndex = presets.Count - 1;
            await Task.Delay(100);
            Assert.Equal(presets.Count - 1, combo.SelectedIndex);
            window.FindControl<TextBox>("AssistantBaseUrl")!.Text = "https://my.proxy/v1";
            window.FindControl<TextBox>("AssistantModel")!.Focus();
            window.FindControl<TextBox>("AssistantModel")!.Text = "x";
            window.FindControl<TextBox>("AssistantBaseUrl")!.Focus();
            window.FindControl<TextBox>("AssistantModel")!.Focus();
            await WaitForAsync(() => vm.SelectedPreset.IsCustom && row.IsVisible ? row : null);
            window.Close();
        }, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task SettingsPage_CliPreset_SwapsTheRows_ShowsTheToolsWarningOnlyWhenNeeded_DetectFillsTheCommand_AndAnArgumentEditTurnsItOff()
    {
        var file = Path.GetTempFileName();
        try
        {
            await Headless.Session.Dispatch(async () =>
            {
                var (window, vm, store) = await OpenSettingsAsync(new AssistantSettings(Model: "m"), find: n => n == "codex" ? file : null);
                var combo = window.FindControl<ComboBox>("AssistantProviderBox")!;
                var urlRow = window.FindControl<Control>("AssistantBaseUrlRow")!;
                var keyRow = window.FindControl<Control>("AssistantKeyRow")!;
                var cliRows = window.FindControl<Control>("AssistantCliRows")!;
                var notice = window.FindControl<Control>("AssistantCliNotice")!;
                var tools = window.FindControl<TextBlock>("AssistantToolsWarning")!;
                Assert.True(urlRow.IsVisible);
                Assert.False(cliRows.IsVisible);
                Assert.False(notice.IsVisible);

                var presets = AssistantSettingsViewModel.Presets.ToList();
                combo.SelectedIndex = presets.FindIndex(p => p.Cli?.Program == "claude");
                await WaitForAsync(() => cliRows.IsVisible ? cliRows : null);
                Assert.False(urlRow.IsVisible);
                Assert.False(keyRow.IsVisible);
                Assert.True(notice.IsVisible);
                Assert.Equal(vm.ThirdPartyText, window.FindControl<TextBlock>("AssistantThirdParty")!.Text);
                Assert.False(tools.IsVisible);

                combo.SelectedIndex = presets.FindIndex(p => p.Cli?.Program == "codex");
                await WaitForAsync(() => tools.IsVisible ? tools : null);
                Assert.Equal(Text("assistant.cli.toolsWarning"), tools.Text);
                Assert.Equal(file, store.Current.Assistant!.CliCommand);
                Assert.Equal(file, window.FindControl<TextBox>("AssistantCliCommand")!.Text);

                window.FindControl<TextBox>("AssistantCliCommand")!.Text = "";
                await vm.UpdateAsync(s => s with { CliCommand = "" });
                Click(window.FindControl<Button>("AssistantCliDetect")!);
                await WaitForAsync(() => window.FindControl<TextBox>("AssistantCliCommand")!.Text == file ? window : null);
                Assert.Equal(Squill.Presentation.Localization.UiText.Format("assistant.cli.found", file), window.FindControl<TextBlock>("AssistantCliStatus")!.Text);

                await vm.UpdateAsync(s => s with { Enabled = true });
                var args = window.FindControl<TextBox>("AssistantCliArguments")!;
                args.Focus();
                args.Text = "--other {model}";
                window.FindControl<TextBox>("AssistantModel")!.Focus();
                var error = window.FindControl<TextBlock>("AssistantError")!;
                await WaitForAsync(() => error.IsVisible ? error : null);
                Assert.Equal(Text("assistant.cli.turnedOff"), error.Text);
                Assert.False(store.Current.Assistant!.Enabled);
                window.Close();
            }, TestContext.Current.CancellationToken);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public async Task PreviewWindow_ForACli_ShowsTheNoteAndTheCommandSectionFirst()
    {
        await Headless.Session.Dispatch(async () =>
        {
            var owner = new Window();
            owner.Show();
            var settings = new AssistantSettings(Enabled: true, Provider: AssistantProviderKind.Cli, Model: "m", CliCommand: "C:\\tools\\claude.exe", CliArguments: "-p");
            var input = new AssistantContextInput("hi", "", "", "", [], new SchemaSnapshot(null, []), ConnectionEnvironment.None, false);
            var preview = AssistantContextBuilder.Build(input, settings);
            var model = new AssistantPreviewViewModel(preview);
            var shown = AssistantPreviewWindow.ShowAsync(owner, preview);
            var window = owner.OwnedWindows.OfType<AssistantPreviewWindow>().Single();
            Assert.NotEqual("", model.CliNoteText);
            Assert.Contains(Parts<TextBlock>(window), t => t.Text == model.CliNoteText);
            Assert.Equal(model.Sections[0].Title, Parts<Expander>(window).First().Header);
            Assert.True(Parts<Expander>(window).First().IsExpanded);
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Assert.False(await shown);
            owner.Close();
        }, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task SettingsPage_OpensOnTheAiPage_WhenAsked()
    {
        await Headless.Session.Dispatch(async () =>
        {
            var (window, _, _) = await OpenSettingsAsync();
            window.ShowAssistantPage();
            Assert.True(window.FindControl<Control>("PageAssistant")!.IsVisible);
            Assert.False(window.FindControl<Control>("PageAppearance")!.IsVisible);
            window.Close();
        }, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task PanelGearAndSetUp_RunTheOpenSettingsHook()
    {
        await Headless.Session.Dispatch(async () =>
        {
            var calls = 0;
            var before = AssistantPanel.OpenSettings;
            AssistantPanel.OpenSettings = () => calls++;
            try
            {
                var (panel, window) = await ShowAsync(Vm(false, enabled: false));
                Click(Parts<Button>(panel).Single(b => b.Content as string == Text("assistant.setUp")));
                Assert.Equal(1, calls);
                var gear = Parts<Button>(panel).Single(b => global::Avalonia.Controls.ToolTip.GetTip(b) as string == Text("assistant.settings"));
                Click(gear);
                Assert.Equal(2, calls);
                window.Close();
            }
            finally
            {
                AssistantPanel.OpenSettings = before;
            }
        }, TestContext.Current.CancellationToken);
    }

    private static string UiSendText() => Squill.Presentation.Localization.UiText.Get("assistant.send");
}

internal static class AssistantUiTestExtensions
{
    public static Button GetVisualDescendantButton(this Window window, string content) =>
        global::Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(window).OfType<Button>().Single(b => b.Content as string == content);
}
