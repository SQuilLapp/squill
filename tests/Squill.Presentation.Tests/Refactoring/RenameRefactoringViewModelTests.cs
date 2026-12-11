using Squill.Core;
using Squill.Data;
using Squill.Platform.Settings;
using Squill.Platform.Storage;
using Squill.Presentation.Editor;
using Squill.Presentation.Query;
using Squill.Presentation.Refactoring;
using Squill.Presentation.Sessions;
using Squill.Sql.Refactoring;
using Xunit;

namespace Squill.Presentation.Tests.Refactoring;

public sealed class RenameRefactoringViewModelTests
{
    private const string TabText = "SELECT name FROM people;\nSELECT 'people';";

    private static readonly TableInfo People = new(
        "public", "people", TableKind.Table,
        [new ColumnDefinition("id", "integer", false, true, null, true), new ColumnDefinition("name", "text", true, false, null)],
        [], [], "people_pkey");

    private sealed class Reader : IResultReader
    {
        public IReadOnlyList<ColumnInfo> Columns => [];
        public long RecordsAffected => -1;
        public ValueTask<object?[][]?> ReadBatchAsync(int maxRows, CancellationToken cancellationToken) => ValueTask.FromResult<object?[][]?>(null);
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class Conn : IDatabaseConnection
    {
        public List<string> Executed { get; } = [];
        public bool Fail { get; set; }
        public string ServerVersion => "1";

        public ValueTask<IResultReader> ExecuteAsync(string sql, IReadOnlyList<QueryParameter> parameters, CancellationToken cancellationToken)
        {
            if (Fail && sql.StartsWith("ALTER", StringComparison.Ordinal))
                throw new InvalidOperationException("boom");
            Executed.Add(sql);
            return ValueTask.FromResult<IResultReader>(new Reader());
        }

        public ValueTask<IReadOnlyList<string>> ListDatabasesAsync(CancellationToken cancellationToken) => ValueTask.FromResult<IReadOnlyList<string>>([]);
        public ValueTask<SchemaSnapshot> ReadSchemaAsync(CancellationToken cancellationToken) => ValueTask.FromResult(SchemaSnapshot.Empty);
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class History : IQueryHistoryStore
    {
        public ValueTask AppendAsync(HistoryEntry e, CancellationToken ct) => ValueTask.CompletedTask;
        public ValueTask<IReadOnlyList<HistoryEntry>> ListAsync(int max, CancellationToken ct) => ValueTask.FromResult<IReadOnlyList<HistoryEntry>>([]);
        public ValueTask ClearAsync(CancellationToken ct) => ValueTask.CompletedTask;
    }

    private sealed class Settings : ISettingsStore
    {
        public ValueTask<AppSettings> LoadAsync(CancellationToken ct) => ValueTask.FromResult(AppSettings.Default);
        public ValueTask SaveAsync(AppSettings settings, CancellationToken ct) => ValueTask.CompletedTask;
    }

    private sealed class Snippets(params Snippet[] items) : ISnippetStore
    {
        public List<Snippet> Items { get; } = [.. items];
        public ValueTask<IReadOnlyList<Snippet>> ListAsync(CancellationToken ct) => ValueTask.FromResult<IReadOnlyList<Snippet>>([.. Items]);

        public ValueTask SaveAsync(Snippet snippet, CancellationToken ct)
        {
            Items[Items.FindIndex(s => s.Id == snippet.Id)] = snippet;
            return ValueTask.CompletedTask;
        }

        public ValueTask DeleteAsync(Guid id, CancellationToken ct) => ValueTask.CompletedTask;
    }

    private sealed class Fixture
    {
        public Fixture(ConnectionEnvironment env = ConnectionEnvironment.None, DatabaseDialect dialect = DatabaseDialect.PostgreSql)
        {
            Session = new ConnectionSession(
                new ConnectionProfile(Guid.NewGuid(), "p", dialect, "h", 1, "shop", "u", null, null, env),
                Connection, new SchemaSnapshot("public", [People]), null);
            Editor = new StubSqlEditor { Text = TabText };
            Tab = new QueryTabViewModel(Session, Editor, new History(), new Settings(), new ImmediateDispatcher(), Dialogs) { Title = "Q1" };
            Store = new Snippets(new Snippet(Guid.NewGuid(), "all", "SELECT * FROM people"));
        }

        public Conn Connection { get; } = new();
        public FakeDialogService Dialogs { get; } = new();
        public ConnectionSession Session { get; }
        public StubSqlEditor Editor { get; }
        public QueryTabViewModel Tab { get; }
        public Snippets Store { get; }

        public RenameRefactoringViewModel Make(RenameTarget target) => new(
            Session, target, [new OpenTabsRenameSource([Tab]), new SnippetsRenameSource(Store)], Dialogs) { NewName = target.Kind == RenameTargetKind.Table ? "person" : "label" };
    }

    [Fact]
    public async Task Preview_lists_the_ddl_then_each_text_with_its_lines()
    {
        var f = new Fixture();
        var vm = f.Make(RenameTarget.ForTable("public", "people"));

        await vm.RefreshPreviewAsync(TestContext.Current.CancellationToken);

        Assert.Equal("", vm.Error);
        Assert.Equal(3, vm.Preview.Count);
        Assert.Contains(vm.Preview[0].Statements, s => s.Contains("RENAME TO", StringComparison.Ordinal));
        var tab = vm.Preview[1];
        Assert.Equal("Q1", tab.Label);
        var edit = Assert.Single(tab.Edits);
        Assert.Equal(new RenamePreviewEdit(1, "SELECT name FROM people;", "SELECT name FROM person;"), edit);
        Assert.Equal("all", vm.Preview[2].Label);
    }

    [Theory]
    [InlineData("", "empty")]
    [InlineData("people", "current")]
    public async Task Invalid_new_name_is_refused(string name, string reason)
    {
        using var _ = Squill.Presentation.Localization.UiText.Override(Squill.Presentation.Localization.UiLanguage.English);
        var vm = new Fixture().Make(RenameTarget.ForTable("public", "people"));
        vm.NewName = name;

        await vm.RefreshPreviewAsync(TestContext.Current.CancellationToken);

        Assert.Contains(reason, vm.Error, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(vm.Preview);
    }

    [Fact]
    public async Task Existing_column_name_is_refused()
    {
        var vm = new Fixture().Make(RenameTarget.ForColumn("public", "people", "name"));
        vm.NewName = "id";

        await vm.RefreshPreviewAsync(TestContext.Current.CancellationToken);

        Assert.NotEqual("", vm.Error);
    }

    [Fact]
    public async Task Apply_runs_the_ddl_edits_the_tab_once_and_saves_the_snippet()
    {
        var f = new Fixture();
        var vm = f.Make(RenameTarget.ForTable("public", "people"));
        var changes = 0;
        f.Editor.TextChanged += (_, _) => changes++;

        await vm.ApplyAsync(TestContext.Current.CancellationToken);

        Assert.True(vm.IsApplied);
        Assert.Contains(f.Connection.Executed, s => s.Contains("RENAME TO", StringComparison.Ordinal));
        Assert.Equal("SELECT name FROM person;\nSELECT 'people';", f.Editor.Text);
        Assert.Equal(1, changes);
        Assert.Equal("SELECT * FROM person", f.Store.Items[0].Sql);
    }

    [Fact]
    public async Task Ddl_failure_leaves_the_texts_untouched()
    {
        var f = new Fixture();
        f.Connection.Fail = true;
        var vm = f.Make(RenameTarget.ForTable("public", "people"));

        await vm.ApplyAsync(TestContext.Current.CancellationToken);

        Assert.False(vm.IsApplied);
        Assert.Single(f.Dialogs.Errors);
        Assert.Equal(TabText, f.Editor.Text);
        Assert.Equal("SELECT * FROM people", f.Store.Items[0].Sql);
    }

    [Fact]
    public async Task Production_asks_for_the_confirmation_and_declining_changes_nothing()
    {
        var f = new Fixture(ConnectionEnvironment.Production);
        f.Dialogs.ProductionResult = new(false, false);
        var vm = f.Make(RenameTarget.ForTable("public", "people"));

        await vm.ApplyAsync(TestContext.Current.CancellationToken);

        Assert.Single(f.Dialogs.ProductionRequests);
        Assert.False(vm.IsApplied);
        Assert.Empty(f.Connection.Executed);
        Assert.Equal("SELECT * FROM people", f.Store.Items[0].Sql);
    }

    [Fact]
    public async Task Disabled_scopes_and_database_are_left_alone()
    {
        var f = new Fixture();
        var vm = f.Make(RenameTarget.ForTable("public", "people"));
        vm.RenameDatabaseObject = false;
        vm.Scopes[1].IsEnabled = false;

        await vm.ApplyAsync(TestContext.Current.CancellationToken);

        Assert.Empty(f.Connection.Executed);
        Assert.Equal("SELECT * FROM people", f.Store.Items[0].Sql);
        Assert.Equal("SELECT name FROM person;\nSELECT 'people';", f.Editor.Text);
    }

    [Fact]
    public async Task Preview_rows_flatten_to_header_statements_and_before_after_lines()
    {
        var f = new Fixture();
        var vm = f.Make(RenameTarget.ForTable("public", "people"));
        await vm.RefreshPreviewAsync(TestContext.Current.CancellationToken);

        var rows = RenamePreviewRows.Flatten(vm.Preview);

        Assert.Equal(RenamePreviewRowKind.Header, rows[0].Kind);
        Assert.Contains(rows, r => r.Kind == RenamePreviewRowKind.Statement && r.Text.Contains("RENAME TO", StringComparison.Ordinal));
        var before = rows.First(r => r.Kind == RenamePreviewRowKind.Before);
        var after = rows[rows.ToList().IndexOf(before) + 1];
        Assert.Equal(("SELECT name FROM people;", "SELECT name FROM person;"), (before.Text, after.Text));
        Assert.Contains(rows, r => r.Kind == RenamePreviewRowKind.Header && r.Text.EndsWith(": Q1", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("people", false)]
    [InlineData("name", true)]
    public void Rename_command_of_the_tab_asks_for_the_table_or_column_under_the_caret(string word, bool column)
    {
        var f = new Fixture();
        f.Editor.CaretOffset = TabText.IndexOf(word, StringComparison.Ordinal) + 1;
        RenameTarget? asked = null;
        f.Tab.RenameRequested += t => asked = t;

        f.Tab.RenameCommand.Execute(null);

        Assert.Equal(column ? RenameTarget.ForColumn("public", "people", "name") : RenameTarget.ForTable("public", "people"), asked);
    }

    [Fact]
    public async Task Apply_on_a_read_only_engine_sends_nothing_and_leaves_the_texts_alone()
    {
        var f = new Fixture(ConnectionEnvironment.Production, DatabaseDialect.ClickHouse);
        var vm = f.Make(RenameTarget.ForTable("public", "people"));

        await vm.ApplyAsync(TestContext.Current.CancellationToken);

        Assert.NotEqual("", vm.Error);
        Assert.False(vm.IsApplied);
        Assert.Empty(f.Connection.Executed);
        Assert.Empty(f.Dialogs.ProductionRequests);
        Assert.Equal(TabText, f.Editor.Text);
    }
}
