using Squill.Core;
using Squill.Data;
using Squill.Data.Sqlite;
using Squill.Platform.Settings;
using Squill.Platform.Storage;
using Squill.Presentation.Editor;
using Squill.Presentation.Localization;
using Squill.Presentation.Query;
using Squill.Presentation.Results;
using Squill.Presentation.Sessions;
using Xunit;

namespace Squill.Presentation.Tests.Query;

public sealed class ForeignKeyCellButtonTests : IAsyncLifetime
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"squill-{Guid.NewGuid():N}.db");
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
            "INSERT INTO cchild VALUES (1, 1, 2), (2, 1, NULL)",
            "CREATE TABLE orphan (id INTEGER PRIMARY KEY, g INTEGER REFERENCES ghost(id))",
            // Column "a" belongs to a single key and to a composite key.
            "CREATE TABLE multi (id INTEGER PRIMARY KEY, a INTEGER, b INTEGER, FOREIGN KEY (a) REFERENCES parent(id), FOREIGN KEY (a, b) REFERENCES cparent(a, b))",
            "INSERT INTO multi VALUES (1, 1, 2), (2, 1, NULL)",
        })
            await (await _connection.ExecuteAsync(sql, [], CancellationToken.None)).DisposeAsync();
        var schema = await _connection.ReadSchemaAsync(CancellationToken.None);
        _editor = new StubSqlEditor();
        _tab = new QueryTabViewModel(new ConnectionSession(profile, _connection, schema, null), _editor, new History(), new Settings(), new ImmediateDispatcher(), new FakeDialogService());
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

    [Fact]
    public async Task NavigableColumns_ListsTheKeyColumnsOnly()
    {
        var result = await RunAsync("SELECT * FROM child");

        Assert.Equal([1], result.NavigableColumns);
    }

    [Fact]
    public async Task NavigableColumns_UnknownSource_IsEmpty()
    {
        var result = await RunAsync("SELECT child.parent_id FROM child JOIN parent ON parent.id = child.parent_id");

        Assert.Empty(result.NavigableColumns);
    }

    [Fact]
    public async Task NavigableColumns_ReferencedTableMissing_IsEmpty()
    {
        var result = await RunAsync("SELECT * FROM orphan");

        Assert.Empty(result.NavigableColumns);
        Assert.False(result.CanFollowAt(0, 1));
    }

    [Fact]
    public async Task NavigableColumns_RenamedColumn_IsEmpty()
    {
        var result = await RunAsync("SELECT id, parent_id AS c FROM child");

        Assert.Empty(result.NavigableColumns);
    }

    [Fact]
    public async Task CanFollowAt_NonNullKeyCell_IsTrueAndNullIsFalse()
    {
        var result = await RunAsync("SELECT * FROM child ORDER BY id");

        Assert.True(result.CanFollowAt(0, 1));
        Assert.False(result.CanFollowAt(1, 1));
        Assert.False(result.CanFollowAt(0, 0));
    }

    [Fact]
    public async Task CanFollowAt_CompositeKeyWithANullColumn_IsFalse()
    {
        var result = await RunAsync("SELECT * FROM cchild ORDER BY id");

        Assert.True(result.CanFollowAt(0, 1));
        Assert.True(result.CanFollowAt(0, 2));
        Assert.False(result.CanFollowAt(1, 1));
        Assert.False(result.CanFollowAt(1, 2));
    }

    [Fact]
    public async Task CanFollowAt_OutOfRange_IsFalse()
    {
        var result = await RunAsync("SELECT * FROM child ORDER BY id");

        Assert.False(result.CanFollowAt(-1, 1));
        Assert.False(result.CanFollowAt(result.DisplayGrid!.RowCount, 1));
        Assert.False(result.CanFollowAt(0, -1));
    }

    [Fact]
    public async Task CanFollowAt_DeletedRow_IsFalse()
    {
        var result = await RunAsync("SELECT * FROM child ORDER BY id");
        Assert.NotNull(result.Editor);
        Assert.True(result.CanFollowAt(0, 1));

        result.Editor.Grid.DeleteRow(0);

        Assert.False(result.CanFollowAt(0, 1));
        Assert.True(result.CanFollowAt(2, 1));
    }

    [Fact]
    public async Task CanFollowAt_ThroughAFilterView_UsesTheViewRows()
    {
        var result = await RunAsync("SELECT * FROM child ORDER BY id");
        result.View!.AddFilter(new GridFilter(2, GridFilterOperator.Equals, "b", null));
        await result.View.WhenIdle();

        Assert.Equal(1, result.DisplayGrid!.RowCount);
        Assert.False(result.CanFollowAt(0, 1));

        result.View.ClearFilters();
        result.View.AddFilter(new GridFilter(2, GridFilterOperator.Equals, "c", null));
        await result.View.WhenIdle();

        Assert.Equal(1, result.DisplayGrid!.RowCount);
        Assert.True(result.CanFollowAt(0, 1));
    }

    [Fact]
    public async Task CanFollowAt_AllocatesNothing()
    {
        var result = await RunAsync("SELECT * FROM cchild ORDER BY id");
        _ = result.CanFollowAt(0, 1);

        var before = GC.GetAllocatedBytesForCurrentThread();
        var hits = 0;
        for (var i = 0; i < 1000; i++)
            hits += result.CanFollowAt(i % 2, 1 + i % 2) ? 1 : 0;
        var after = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0, after - before);
        Assert.Equal(500, hits);
    }

    [Fact]
    public async Task FollowChoicesAt_OneKey_OneChoice()
    {
        var result = await RunAsync("SELECT * FROM child ORDER BY id");

        var choice = Assert.Single(result.FollowChoicesAt(0, 1));
        Assert.Equal("parent", choice.ReferencedTable);
        Assert.Empty(result.FollowChoicesAt(1, 1));
    }

    [Fact]
    public async Task FollowChoicesAt_ColumnInTwoKeys_ListsBothInSchemaOrder_AndDropsNullOnes()
    {
        var result = await RunAsync("SELECT * FROM multi ORDER BY id");

        Assert.Equal(result.ForeignKeysAt(1).Select(k => k.Name), result.FollowChoicesAt(0, 1).Select(k => k.Name));
        Assert.Equal(2, result.FollowChoicesAt(0, 1).Count);
        Assert.Equal(["parent"], result.FollowChoicesAt(1, 1).Select(k => k.ReferencedTable));
    }

    [Fact]
    public async Task FollowChoicesAt_FirstChoice_RaisesTheSameRequestAsTheMenu()
    {
        var result = await RunAsync("SELECT * FROM child ORDER BY id");
        List<FollowRequest> got = [];
        result.FollowRequested += got.Add;

        result.OpenReferencedRowCommand.Execute(new KeyJump(0, result.FollowChoicesAt(0, 1)[0]));
        result.OpenReferencedRowCommand.Execute(new KeyJump(0, result.ForeignKeysAt(1)[0]));

        Assert.Equal(2, got.Count);
        Assert.Equal(got[1].Sql, got[0].Sql);
        Assert.Equal(got[1].Values, got[0].Values);
    }

    [Fact]
    public async Task FollowTipAt_English()
    {
        using var language = UiText.Override(UiLanguage.English);
        var single = await RunAsync("SELECT * FROM child ORDER BY id");

        Assert.Equal("Open parent · id", single.FollowTipAt(0, 1, ""));
        Assert.Equal("Open parent · id (Ctrl+B)", single.FollowTipAt(0, 1, "Ctrl+B"));
        Assert.Null(single.FollowTipAt(1, 1, "Ctrl+B"));

        var several = await RunAsync("SELECT * FROM multi ORDER BY id");
        Assert.Equal("Choose the row to open: 2 keys", several.FollowTipAt(0, 1, ""));
    }

    [Fact]
    public async Task FollowTipAt_French()
    {
        using var language = UiText.Override(UiLanguage.French);
        var single = await RunAsync("SELECT * FROM child ORDER BY id");
        Assert.Equal("Ouvrir parent · id (Ctrl+B)", single.FollowTipAt(0, 1, "Ctrl+B"));

        var several = await RunAsync("SELECT * FROM multi ORDER BY id");
        Assert.Equal("Choisir la ligne à ouvrir : 2 clés", several.FollowTipAt(0, 1, ""));
    }

    [Fact]
    public async Task FollowChoiceText_SingleAndCompositeKey()
    {
        var single = await RunAsync("SELECT * FROM child");
        var composite = await RunAsync("SELECT * FROM cchild");

        Assert.Equal("parent · id (parent_id)", ResultViewModel.FollowChoiceText(single.ForeignKeysAt(1)[0]));
        Assert.Equal("cparent · a, b (a, b)", ResultViewModel.FollowChoiceText(composite.ForeignKeysAt(1)[0]));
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
