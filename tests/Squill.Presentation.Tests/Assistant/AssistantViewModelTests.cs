using Squill.Core;
using Squill.Platform.Assistant;
using Squill.Platform.Secrets;
using Squill.Platform.Settings;
using Squill.Presentation.Assistant;
using Squill.Presentation.Editor;
using Squill.Presentation.Results;
using Xunit;

namespace Squill.Presentation.Tests.Assistant;

public sealed class AssistantViewModelTests
{
    private sealed class FakeProvider(string reply = "```sql\nselect 1\n```") : IAssistantProvider
    {
        public List<AssistantRequest> Requests { get; } = [];
        public Exception? Throw { get; set; }
        public TaskCompletionSource? Gate { get; set; }

        public async Task<AssistantReply> CompleteAsync(AssistantRequest request, CancellationToken ct)
        {
            Requests.Add(request);
            if (Gate is { } g)
                await g.Task.WaitAsync(ct);
            return Throw is { } t ? throw t : new AssistantReply(reply, null, null);
        }
    }

    private sealed class MemorySettings(AppSettings s) : ISettingsStore
    {
        public ValueTask<AppSettings> LoadAsync(CancellationToken ct) => ValueTask.FromResult(s);
        public ValueTask SaveAsync(AppSettings settings, CancellationToken ct) => ValueTask.CompletedTask;
    }

    private static readonly SchemaSnapshot Schema = new(null,
        [new(null, "orders", TableKind.Table, [new("id", "int", false, true, null), new("note", "text", true, false, null)], [], [])]);

    private static (AssistantViewModel Vm, StubSqlEditor Editor, FakeProvider Provider, InMemorySecretStore Secrets) Make(
        bool enabled = true, bool key = true, ConnectionEnvironment env = ConnectionEnvironment.None, AssistantFailure? failure = null, string reply = "```sql\nselect 1\n```",
        bool sampleRows = false, IGridDataSource? grid = null)
    {
        var editor = new StubSqlEditor { Text = "select * from orders" };
        var provider = new FakeProvider(reply);
        var secrets = new InMemorySecretStore();
        if (key)
            secrets.SetAsync(SecretKeys.AssistantKey(AssistantProviderKind.OpenAiCompatible.ToString()), "k", TestContext.Current.CancellationToken).AsTask().Wait();
        var settings = AppSettings.Default with { Assistant = new AssistantSettings(Enabled: enabled, Model: "m", SendSampleRows: sampleRows) };
        var profile = new ConnectionProfile(Guid.NewGuid(), "p", DatabaseDialect.PostgreSql, "h", 1, "d", "u", null, null, env);
        var vm = new AssistantViewModel(editor, profile, () => Schema, new MemorySettings(settings), secrets, _ => provider, () => failure, null, () => grid);
        return (vm, editor, provider, secrets);
    }

    [Fact]
    public async Task Generate_BuildsPreviewAndSendsOnlyAfterConfirm()
    {
        var (vm, _, provider, _) = Make();
        vm.Action = AssistantAction.Generate;
        vm.Prompt = "count orders";
        await vm.PrepareAsync(TestContext.Current.CancellationToken);
        Assert.NotNull(vm.Preview);
        Assert.Contains("count orders", vm.Preview.Text);
        Assert.Contains("CREATE TABLE orders", vm.Preview.Text);
        Assert.Empty(provider.Requests);
        await vm.SendAsync(TestContext.Current.CancellationToken);
        Assert.Single(provider.Requests);
        Assert.Equal("select 1", Assert.Single(vm.Blocks).Text);
        Assert.True(vm.Blocks[0].IsSql);
    }

    [Fact]
    public async Task Refresh_ReportsWhetherTheFeatureIsOn_ForTheToolbarEntry()
    {
        var off = Make(enabled: false).Vm;
        await off.RefreshAsync(TestContext.Current.CancellationToken);
        Assert.False(off.IsFeatureEnabled);
        var on = Make().Vm;
        await on.RefreshAsync(TestContext.Current.CancellationToken);
        Assert.True(on.IsFeatureEnabled);
    }

    [Fact]
    public async Task CancelPreview_SendsNothing()
    {
        var (vm, _, provider, _) = Make();
        await vm.BeginAsync(AssistantAction.Explain, TestContext.Current.CancellationToken);
        Assert.NotNull(vm.Preview);
        vm.CancelPreview();
        await vm.SendAsync(TestContext.Current.CancellationToken);
        Assert.Empty(provider.Requests);
    }

    [Fact]
    public async Task Explain_UsesStatementAtCaretAndResolvesReferencedTables()
    {
        var (vm, _, _, _) = Make();
        await vm.BeginAsync(AssistantAction.Explain, TestContext.Current.CancellationToken);
        Assert.Contains("select * from orders", vm.Preview!.Text);
        Assert.Contains("CREATE TABLE orders", vm.Preview.Text);
    }

    [Fact]
    public async Task Explain_NoStatement_ShowsError()
    {
        var (vm, editor, _, _) = Make();
        editor.Text = "";
        await vm.BeginAsync(AssistantAction.Explain, TestContext.Current.CancellationToken);
        Assert.Null(vm.Preview);
        Assert.NotEmpty(vm.Error);
    }

    [Fact]
    public async Task Fix_SendsStatementAndError_ShowsDiff_ApplyReplacesStatement()
    {
        var failure = new AssistantFailure("select * form orders", "syntax error at or near \"form\"");
        var (vm, editor, provider, _) = Make(failure: failure, reply: "Typo.\n```sql\nselect * from orders\n```");
        editor.Text = "-- a\nselect * form orders;";
        await vm.BeginAsync(AssistantAction.Fix, TestContext.Current.CancellationToken);
        Assert.Contains("syntax error", vm.Preview!.Text);
        await vm.SendAsync(TestContext.Current.CancellationToken);
        Assert.Equal(2, vm.Blocks.Count);
        Assert.Contains(vm.Diff, r => r.Mark != Presentation.Compare.LineMark.Same);
        Assert.True(vm.Apply(vm.Blocks[1]));
        Assert.Equal("-- a\nselect * from orders;", editor.Text);
        Assert.Single(provider.Requests);
    }

    [Fact]
    public async Task Fix_StatementChanged_DoesNotReplace()
    {
        var (vm, editor, _, _) = Make(failure: new("select 1 form", "err"));
        editor.Text = "select 1 form";
        await vm.BeginAsync(AssistantAction.Fix, TestContext.Current.CancellationToken);
        await vm.SendAsync(TestContext.Current.CancellationToken);
        editor.Text = "other";
        Assert.False(vm.Apply(vm.Blocks[0]));
        Assert.Equal("other", editor.Text);
        Assert.NotEmpty(vm.Error);
    }

    [Fact]
    public async Task Fix_WithoutFailure_ShowsError()
    {
        var (vm, _, _, _) = Make();
        await vm.BeginAsync(AssistantAction.Fix, TestContext.Current.CancellationToken);
        Assert.Null(vm.Preview);
        Assert.NotEmpty(vm.Error);
    }

    [Fact]
    public async Task ProviderError_IsShown()
    {
        var (vm, _, provider, _) = Make();
        provider.Throw = new AssistantException(AssistantErrorKind.RateLimited, "slow down");
        await vm.BeginAsync(AssistantAction.Explain, TestContext.Current.CancellationToken);
        await vm.SendAsync(TestContext.Current.CancellationToken);
        Assert.Equal("slow down", vm.Error);
        Assert.False(vm.IsBusy);
        Assert.Equal(0, vm.HistoryCount);
    }

    [Fact]
    public async Task Cancel_StopsRequestInFlight()
    {
        var (vm, _, provider, _) = Make();
        provider.Gate = new TaskCompletionSource();
        await vm.BeginAsync(AssistantAction.Explain, TestContext.Current.CancellationToken);
        var send = vm.SendAsync(TestContext.Current.CancellationToken);
        Assert.True(vm.IsBusy);
        vm.Cancel();
        await send;
        Assert.False(vm.IsBusy);
        Assert.Empty(vm.Blocks);
        Assert.Equal("", vm.Error);
    }

    [Fact]
    public async Task Insert_Replace_ChangeOnlyTheEditorText()
    {
        var (vm, editor, provider, _) = Make();
        editor.Text = "abc";
        editor.CaretOffset = 1;
        var block = new AssistantBlock("X", true);
        vm.InsertAtCaret(block);
        Assert.Equal("aXbc", editor.Text);
        editor.Selection = new TextRange(1, 1);
        vm.ReplaceSelection(new AssistantBlock("YY", true));
        Assert.Equal("aYYbc", editor.Text);
        Assert.Empty(provider.Requests);
    }

    [Fact]
    public async Task History_KeepsLastSixExchangesAndSendsThemAlong()
    {
        var (vm, _, provider, _) = Make();
        await vm.BeginAsync(AssistantAction.Explain, TestContext.Current.CancellationToken);
        for (var i = 0; i < 8; i++)
        {
            await vm.PrepareAsync(TestContext.Current.CancellationToken);
            await vm.SendAsync(TestContext.Current.CancellationToken);
        }

        Assert.Equal(12, vm.HistoryCount);
        Assert.Equal(13, provider.Requests[^1].Messages.Count);
        vm.Clear();
        Assert.Equal(0, vm.HistoryCount);
    }

    [Fact]
    public async Task Disabled_And_NoKey_GiveReasonAndNoPreview()
    {
        var (off, _, _, _) = Make(enabled: false);
        await off.BeginAsync(AssistantAction.Explain, TestContext.Current.CancellationToken);
        Assert.NotEmpty(off.DisabledReason);
        Assert.Null(off.Preview);
        var (nokey, _, _, _) = Make(key: false);
        await nokey.BeginAsync(AssistantAction.Explain, TestContext.Current.CancellationToken);
        Assert.NotEmpty(nokey.DisabledReason);
        Assert.NotEqual(off.DisabledReason, nokey.DisabledReason);
        Assert.Null(nokey.Preview);
    }

    [Fact]
    public async Task Production_RedactsLiteralsOfStatementAndError()
    {
        var (vm, editor, _, _) = Make(env: ConnectionEnvironment.Production);
        editor.Text = "select * from orders where note = 'secret'";
        await vm.BeginAsync(AssistantAction.Explain, TestContext.Current.CancellationToken);
        Assert.DoesNotContain("secret", vm.Preview!.Text);
        Assert.NotNull(vm.Preview.Warning);
    }

    [Fact]
    public void Split_OffersEachSqlBlockSeparately()
    {
        var blocks = AssistantViewModel.Split("A\n```sql\nselect 1\n```\nB\n```\nselect 2\n```");
        Assert.Equal(["A", "select 1", "B", "select 2"], blocks.Select(b => b.Text));
        Assert.Equal([false, true, false, true], blocks.Select(b => b.IsSql));
    }

    private sealed class FakeGrid(int rows, bool throws = false) : IGridDataSource
    {
        public IReadOnlyList<ColumnInfo> Columns { get; } = [new("id", "int", typeof(int), false, 0), new("note", "text", typeof(string), true, 1)];
        public long RowCount => rows;
        public bool IsComplete => true;
        public bool IsTruncated => false;
        public event EventHandler? Changed { add { } remove { } }

        public object? GetCell(long row, int column) =>
            throws ? throw new InvalidOperationException("read") : column == 0 ? (int)row : row == 1 ? null : "n" + row;
    }

    private static async Task<AssistantViewModel> Explain(AssistantViewModel vm, bool tick)
    {
        await vm.RefreshAsync(TestContext.Current.CancellationToken);
        vm.IncludeSampleRows = tick;
        await vm.BeginAsync(AssistantAction.Explain, TestContext.Current.CancellationToken);
        return vm;
    }

    [Fact]
    public async Task SampleRows_NotSentByDefault_AndNeverReadFromTheGrid()
    {
        var (vm, _, _, _) = Make(sampleRows: true, grid: new FakeGrid(8, throws: true));
        await Explain(vm, tick: false);
        Assert.DoesNotContain("Sample rows", vm.Preview!.Text);
    }

    [Fact]
    public async Task SampleRows_SettingOff_TickDoesNothing()
    {
        var (vm, _, _, _) = Make(sampleRows: false, grid: new FakeGrid(8, throws: true));
        await Explain(vm, tick: true);
        Assert.False(vm.CanIncludeSampleRows);
        Assert.DoesNotContain("Sample rows", vm.Preview!.Text);
    }

    [Fact]
    public async Task SampleRows_SettingOnAndTicked_FirstFiveRowsInPreviewAndPayload_NullKept()
    {
        var (vm, _, provider, _) = Make(sampleRows: true, grid: new FakeGrid(8));
        await Explain(vm, tick: true);
        Assert.True(vm.CanIncludeSampleRows);
        Assert.Contains("Sample rows (id, note)", vm.Preview!.Text);
        Assert.Contains("n4", vm.Preview.Text);
        Assert.DoesNotContain("n5", vm.Preview.Text);
        await vm.SendAsync(TestContext.Current.CancellationToken);
        Assert.Equal(vm.Preview?.Text ?? provider.Requests[0].Messages[^1].Content, provider.Requests[0].Messages[^1].Content);
        Assert.Contains("Sample rows", provider.Requests[0].Messages[^1].Content);
        Assert.DoesNotContain("n5", provider.Requests[0].Messages[^1].Content);
        Assert.False(vm.IncludeSampleRows);
    }

    [Fact]
    public async Task SampleRows_ProductionConnection_NoRowsAndNoError()
    {
        var (vm, _, _, _) = Make(env: ConnectionEnvironment.Production, sampleRows: true, grid: new FakeGrid(8, throws: true));
        await Explain(vm, tick: true);
        Assert.Equal("", vm.Error);
        Assert.DoesNotContain("Sample rows", vm.Preview!.Text);
    }

    [Fact]
    public async Task SampleRows_ToggleWithOpenPreview_RebuildsIt()
    {
        var (vm, _, _, _) = Make(sampleRows: true, grid: new FakeGrid(3));
        await Explain(vm, tick: false);
        Assert.DoesNotContain("Sample rows", vm.Preview!.Text);
        vm.IncludeSampleRows = true;
        Assert.Contains("Sample rows", vm.Preview!.Text);
        vm.CancelPreview();
        Assert.False(vm.IncludeSampleRows);
    }
}
