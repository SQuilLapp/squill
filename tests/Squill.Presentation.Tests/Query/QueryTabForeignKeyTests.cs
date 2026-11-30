using Squill.Core;
using Squill.Data;
using Squill.Data.Sqlite;
using Squill.Platform.Settings;
using Squill.Platform.Storage;
using Squill.Presentation.Editor;
using Squill.Presentation.Explorer;
using Squill.Presentation.Query;
using Squill.Presentation.Sessions;
using Xunit;

namespace Squill.Presentation.Tests.Query;

public sealed class QueryTabForeignKeyTests : IAsyncLifetime
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"squill-{Guid.NewGuid():N}.db");
    private readonly FakeDialogService _dialogs = new();
    private IDatabaseConnection _connection = null!;
    private StubSqlEditor _editor = null!;
    private QueryTabViewModel _tab = null!;

    public async ValueTask InitializeAsync()
    {
        var profile = new ConnectionProfile(Guid.NewGuid(), "p", DatabaseDialect.Sqlite, null, null, null, null, _file, null);
        _connection = await new SqliteDatabaseProvider().OpenAsync(profile, null, CancellationToken.None);
        foreach (var sql in new[]
        {
            "CREATE TABLE parent (id INTEGER PRIMARY KEY, name TEXT)",
            "INSERT INTO parent VALUES (1, 'one'), (2, 'two')",
            "CREATE TABLE child (id INTEGER PRIMARY KEY, parent_id INTEGER REFERENCES parent(id), note TEXT)",
            "INSERT INTO child VALUES (10, 1, 'a'), (11, NULL, 'b'), (12, 1, 'c')",
            "CREATE TABLE cparent (a INTEGER, b INTEGER, PRIMARY KEY (a, b))",
            "INSERT INTO cparent VALUES (1, 2)",
            "CREATE TABLE cchild (id INTEGER PRIMARY KEY, a INTEGER, b INTEGER, FOREIGN KEY (a, b) REFERENCES cparent(a, b))",
            "INSERT INTO cchild VALUES (1, 1, 2)",
            "CREATE TABLE nopk (x INTEGER REFERENCES parent(id))",
            "INSERT INTO nopk VALUES (2)",
        })
            await (await _connection.ExecuteAsync(sql, [], CancellationToken.None)).DisposeAsync();
        var schema = await _connection.ReadSchemaAsync(CancellationToken.None);
        _editor = new StubSqlEditor();
        _tab = new QueryTabViewModel(new ConnectionSession(profile, _connection, schema, null), _editor, new History(), new Settings(), new ImmediateDispatcher(), _dialogs);
    }

    public async ValueTask DisposeAsync()
    {
        await _connection.DisposeAsync();
        try
        {
            File.Delete(_file);
        }
        catch (IOException)
        {
        }
    }

    private async Task<ResultViewModel> RunAsync(string sql)
    {
        _editor.Text = sql;
        await _tab.RunCommand.ExecuteAsync(null);
        return _tab.Results[0];
    }

    private static FollowRequest Follow(ResultViewModel result, KeyJump jump, bool referencing)
    {
        FollowRequest? got = null;
        result.FollowRequested += r => got = r;
        if (referencing)
            result.OpenReferencingRowsCommand.Execute(jump);
        else
            result.OpenReferencedRowCommand.Execute(jump);
        return got!;
    }

    [Fact]
    public async Task ForeignKeysAt_ReturnsTheKeyOfTheColumnOnly()
    {
        var result = await RunAsync("SELECT * FROM child");

        Assert.Single(result.ForeignKeysAt(1));
        Assert.Empty(result.ForeignKeysAt(0));
        Assert.Empty(result.ForeignKeysAt(2));
    }

    [Fact]
    public async Task ForeignKeysAt_RenamedColumn_DoesNotMatch()
    {
        var result = await RunAsync("SELECT id, parent_id AS pid FROM child");

        Assert.Empty(result.ForeignKeysAt(1));
    }

    [Fact]
    public async Task ForeignKeysAt_KeyColumnNotSelected_IsEmpty()
    {
        var result = await RunAsync("SELECT id, a FROM cchild");

        Assert.Empty(result.ForeignKeysAt(1));
    }

    [Fact]
    public async Task ForeignKeysAt_UnknownSource_IsEmpty()
    {
        var result = await RunAsync("SELECT child.parent_id FROM child JOIN parent ON parent.id = child.parent_id");

        Assert.Empty(result.ForeignKeysAt(0));
        Assert.Empty(result.ReferencingTables(0));
    }

    [Fact]
    public async Task ForeignKeysAt_SourceWithoutPrimaryKey_StillWorks()
    {
        var result = await RunAsync("SELECT * FROM nopk");

        Assert.Null(result.Editor);
        var fk = Assert.Single(result.ForeignKeysAt(0));
        var request = Follow(result, new KeyJump(0, fk), false);
        Assert.Equal("SELECT * FROM \"main\".\"parent\" WHERE \"id\" = :p1", request.Sql);
        Assert.Equal("2", Assert.Single(request.Values).Text);
    }

    [Fact]
    public async Task OpenReferencedRow_BindsTheValue()
    {
        var result = await RunAsync("SELECT * FROM child");
        var fk = result.ForeignKeysAt(1)[0];

        var request = Follow(result, new KeyJump(0, fk), false);

        Assert.Equal("SELECT * FROM \"main\".\"parent\" WHERE \"id\" = :p1", request.Sql);
        Assert.Equal(new ParameterValue("p1", "1", false), Assert.Single(request.Values));
    }

    [Fact]
    public async Task OpenReferencedRow_CompositeKey_BindsEveryColumn()
    {
        var result = await RunAsync("SELECT * FROM cchild");
        var fk = Assert.Single(result.ForeignKeysAt(2));

        var request = Follow(result, new KeyJump(0, fk), false);

        Assert.Equal("SELECT * FROM \"main\".\"cparent\" WHERE \"a\" = :p1 AND \"b\" = :p2", request.Sql);
        Assert.Equal(["1", "2"], request.Values.Select(v => v.Text));
    }

    [Fact]
    public async Task OpenReferencedRow_NullKey_IsDisabled()
    {
        var result = await RunAsync("SELECT * FROM child ORDER BY id");
        var fk = result.ForeignKeysAt(1)[0];

        Assert.True(result.OpenReferencedRowCommand.CanExecute(new KeyJump(0, fk)));
        Assert.False(result.OpenReferencedRowCommand.CanExecute(new KeyJump(1, fk)));
    }

    [Fact]
    public async Task ReferencingTables_ListsTheChildrenAndBuildsTheQuery()
    {
        var result = await RunAsync("SELECT * FROM parent ORDER BY id");

        var refs = result.ReferencingTables(0);
        Assert.Equal(["child", "nopk"], refs.Select(r => r.Child.Name).Order());
        var child = refs.Single(r => r.Child.Name == "child");
        var request = Follow(result, new KeyJump(0, child.Key, child.Child), true);

        Assert.Equal("SELECT * FROM \"main\".\"child\" WHERE \"parent_id\" = :p1", request.Sql);
        Assert.Equal("1", Assert.Single(request.Values).Text);
    }

    [Fact]
    public async Task ReferencingTables_KeyColumnNotSelected_IsEmpty()
    {
        var result = await RunAsync("SELECT name FROM parent");

        Assert.Empty(result.ReferencingTables(0));
    }

    [Fact]
    public async Task OpenReferencedRow_SqlServerDialect_QuotesWithBrackets()
    {
        var result = await RunAsync("SELECT * FROM child");
        result.Dialect = DatabaseDialect.SqlServer;
        var fk = result.ForeignKeysAt(1)[0];

        Assert.Equal("SELECT * FROM [main].[parent] WHERE [id] = :p1", Follow(result, new KeyJump(0, fk), false).Sql);
    }

    [Fact]
    public async Task PresetValues_RunWithoutPromptAndFindTheRow()
    {
        _tab.PresetValues = new() { ["p1"] = new ParameterValue("p1", "2", false) };

        var result = await RunAsync("SELECT * FROM parent WHERE id = :p1");

        Assert.False(_tab.IsParametersPanelOpen);
        Assert.Equal(1, result.Grid!.RowCount);
        Assert.Equal("two", result.Grid.GetCell(0, 1));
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
}
