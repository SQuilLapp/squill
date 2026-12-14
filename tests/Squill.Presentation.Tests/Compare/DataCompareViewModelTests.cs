using Microsoft.Data.Sqlite;
using Squill.Core;
using Squill.Core.Data.Compare;
using Squill.Data;
using Squill.Data.Sqlite;
using Squill.Presentation.Compare;
using Squill.Presentation.Sessions;
using Xunit;

namespace Squill.Presentation.Tests.Compare;

public sealed class DataCompareViewModelTests : IAsyncDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly string[] Create = ["create table t (id integer primary key, name text)"];

    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"squill-dcvm-{Guid.NewGuid():N}");
    private readonly List<IAsyncDisposable> _open = [];

    public DataCompareViewModelTests() => Directory.CreateDirectory(_dir);

    public async ValueTask DisposeAsync()
    {
        foreach (var d in _open)
            await d.DisposeAsync();
        SqliteConnection.ClearAllPools();
        Directory.Delete(_dir, true);
    }

    private sealed class GateConnection(IDatabaseConnection inner) : IDatabaseConnection
    {
        public TaskCompletionSource? Gate { get; set; }
        public string ServerVersion => inner.ServerVersion;

        public async ValueTask<IResultReader> ExecuteAsync(string sql, IReadOnlyList<QueryParameter> parameters, CancellationToken cancellationToken)
        {
            if (Gate is { } gate && sql.StartsWith("SELECT", StringComparison.Ordinal))
                await gate.Task.WaitAsync(cancellationToken);
            return await inner.ExecuteAsync(sql, parameters, cancellationToken);
        }

        public ValueTask<SchemaSnapshot> ReadSchemaAsync(CancellationToken cancellationToken) => inner.ReadSchemaAsync(cancellationToken);

        public ValueTask<IReadOnlyList<string>> ListDatabasesAsync(CancellationToken cancellationToken) => inner.ListDatabasesAsync(cancellationToken);

        public ValueTask DisposeAsync() => inner.DisposeAsync();
    }

    private sealed class Fixture
    {
        public required ConnectionSession Source { get; init; }
        public required ConnectionSession Target { get; init; }
        public required GateConnection SourceGate { get; init; }
        public FakeDialogService Dialogs { get; } = new();
        public DataCompareViewModel Vm { get; set; } = null!;
    }

    private async Task<(ConnectionSession Session, GateConnection Gate)> OpenAsync(string name, ConnectionEnvironment env, string[] sql, DatabaseDialect dialect = DatabaseDialect.Sqlite)
    {
        var profile = new ConnectionProfile(Guid.NewGuid(), name, dialect, null, null, null, null, Path.Combine(_dir, name + ".db"), null, env);
        var gate = new GateConnection(await new SqliteDatabaseProvider().OpenAsync(profile, null, Ct));
        foreach (var s in sql)
        {
            await using var r = await gate.ExecuteAsync(s, [], Ct);
            await r.ReadAllAsync(100, Ct);
        }

        var session = new ConnectionSession(profile, gate, await gate.ReadSchemaAsync(Ct), null);
        _open.Add(session);
        return (session, gate);
    }

    private async Task<Fixture> NewAsync(string[] source, string[] target, ConnectionEnvironment env = ConnectionEnvironment.None, DatabaseDialect dialect = DatabaseDialect.Sqlite)
    {
        var s = await OpenAsync("source", ConnectionEnvironment.None, source, dialect);
        var t = await OpenAsync("target", env, target, dialect);
        var f = new Fixture { Source = s.Session, Target = t.Session, SourceGate = s.Gate };
        f.Vm = new DataCompareViewModel(() => [f.Source, f.Target], f.Dialogs);
        f.Vm.SelectSource(f.Source, "t");
        await f.Vm.TablesTask;
        return f;
    }

    private static string[] Rows(params string[] values) => [.. Create, .. values.Select(v => $"insert into t values {v}")];

    private static async Task<string> TargetRowsAsync(Fixture f)
    {
        await using var r = await f.Target.Connection.ExecuteAsync("select id, name from t order by id", [], Ct);
        return string.Join(",", (await r.ReadAllAsync(100, Ct)).Select(x => $"{x[0]}={x[1]}"));
    }

    [Fact]
    public async Task Identical_tables_have_no_differences()
    {
        var f = await NewAsync(Rows("(1,'a')", "(2,'b')"), Rows("(1,'a')", "(2,'b')"));

        await f.Vm.CompareCommand.ExecuteAsync(null);

        Assert.True(f.Vm.State == CompareState.Ready, f.Vm.FailureText);
        Assert.Empty(f.Vm.Items);
        Assert.Equal(2, f.Vm.Summary!.Identical);
        Assert.False(f.Vm.GenerateScriptCommand.CanExecute(null));
    }

    [Fact]
    public async Task Every_kind_of_difference_is_listed_with_its_key_and_values()
    {
        var f = await NewAsync(Rows("(1,'a')", "(2,'b')", "(3,'c')"), Rows("(1,'a')", "(2,'X')", "(4,'d')"));

        await f.Vm.CompareCommand.ExecuteAsync(null);

        Assert.Equal([RowDifferenceKind.Changed, RowDifferenceKind.OnlyInSource, RowDifferenceKind.OnlyInTarget], f.Vm.Items.Select(i => i.Kind));
        Assert.Equal(["id=2", "id=3", "id=4"], f.Vm.Items.Select(i => i.Key));
        Assert.Equal("name: b → X", f.Vm.Items[0].Changes);
        Assert.Equal(1, f.Vm.Summary!.Identical);
    }

    [Fact]
    public async Task Swap_exchanges_the_sides_discards_the_result_and_keeps_the_table()
    {
        var f = await NewAsync(Rows("(1,'a')", "(2,'b')"), Rows("(1,'a')"));
        await f.Vm.CompareCommand.ExecuteAsync(null);
        Assert.Equal(["id", "name"], f.Vm.ComparedColumns);
        Assert.Equal(1, f.Vm.KeyColumnCount);

        f.Vm.SwapCommand.Execute(null);
        await f.Vm.TablesTask;

        Assert.Same(f.Target, f.Vm.Source!.Session);
        Assert.Same(f.Source, f.Vm.Target!.Session);
        Assert.Equal("t", f.Vm.SourceTable!.Name);
        Assert.Equal(CompareState.Idle, f.Vm.State);
        Assert.Empty(f.Vm.Items);
        Assert.Null(f.Vm.Summary);
    }

    [Fact]
    public async Task Excluding_a_column_ignores_its_differences()
    {
        var f = await NewAsync(Rows("(1,'a')"), Rows("(1,'X')"));
        f.Vm.Columns.Single(c => !c.IsKey).Include = false;

        await f.Vm.CompareCommand.ExecuteAsync(null);

        Assert.Empty(f.Vm.Items);
    }

    [Fact]
    public async Task Generated_script_runs_on_the_target_and_compares_clean()
    {
        var f = await NewAsync(Rows("(1,'a')", "(2,'b')", "(3,'c')"), Rows("(1,'a')", "(2,'X')", "(4,'d')"));
        await f.Vm.CompareCommand.ExecuteAsync(null);
        Assert.False(f.Vm.ExecuteScriptCommand.CanExecute(null));

        f.Vm.GenerateScriptCommand.Execute(null);
        Assert.Equal(3, f.Vm.ScriptChangeCount);
        await f.Vm.ExecuteScriptCommand.ExecuteAsync(null);

        Assert.True(f.Vm.ExecuteError.Length == 0, f.Vm.ExecuteError);
        Assert.Equal("1=a,2=b,3=c", await TargetRowsAsync(f));
        Assert.Empty(f.Vm.Items);
        Assert.Empty(f.Dialogs.ProductionRequests);
    }

    [Fact]
    public async Task Deletes_can_be_left_out_of_the_script()
    {
        var f = await NewAsync(Rows("(1,'a')", "(2,'b')"), Rows("(1,'a')", "(4,'d')"));
        await f.Vm.CompareCommand.ExecuteAsync(null);
        f.Vm.IncludeDeletes = false;

        f.Vm.GenerateScriptCommand.Execute(null);

        Assert.DoesNotContain("DELETE", f.Vm.Script, StringComparison.Ordinal);
        Assert.Contains("INSERT", f.Vm.Script, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_table_without_a_primary_key_is_refused()
    {
        string[] noKey = ["create table t (id integer, name text)"];
        var f = await NewAsync(noKey, noKey);

        Assert.NotEmpty(f.Vm.KeyProblem);
        Assert.False(f.Vm.CompareCommand.CanExecute(null));
    }

    [Fact]
    public async Task Cancelling_a_compare_keeps_the_previous_state()
    {
        var f = await NewAsync(Rows("(1,'a')"), Rows("(2,'b')"));
        f.SourceGate.Gate = new TaskCompletionSource();

        var running = f.Vm.CompareCommand.ExecuteAsync(null);
        Assert.Equal(CompareState.Comparing, f.Vm.State);
        f.Vm.CancelCompareCommand.Execute(null);
        await running;

        Assert.Equal(CompareState.Idle, f.Vm.State);
        Assert.Empty(f.Vm.Items);
    }

    [Fact]
    public async Task Running_on_production_asks_the_confirmation_and_declining_changes_nothing()
    {
        var f = await NewAsync(Rows("(1,'a')"), Rows("(1,'X')"), ConnectionEnvironment.Production);
        await f.Vm.CompareCommand.ExecuteAsync(null);
        f.Vm.GenerateScriptCommand.Execute(null);
        f.Dialogs.ProductionResult = new(false, false);

        await f.Vm.ExecuteScriptCommand.ExecuteAsync(null);

        Assert.Single(f.Dialogs.ProductionRequests);
        Assert.Equal("1=X", await TargetRowsAsync(f));

        f.Dialogs.ProductionResult = new(true, false);
        await f.Vm.ExecuteScriptCommand.ExecuteAsync(null);

        Assert.Equal(2, f.Dialogs.ProductionRequests.Count);
        Assert.Equal("1=a", await TargetRowsAsync(f));
    }

    [Fact]
    public async Task Save_writes_the_script()
    {
        var f = await NewAsync(Rows("(1,'a')"), Rows());
        await f.Vm.CompareCommand.ExecuteAsync(null);
        f.Vm.GenerateScriptCommand.Execute(null);
        var path = Path.Combine(_dir, "out.sql");
        f.Dialogs.SavePathResult = path;

        await f.Vm.SaveAsCommand.ExecuteAsync(null);

        Assert.Equal(f.Vm.Script, await File.ReadAllTextAsync(path, Ct));
    }

    [Fact]
    public async Task Running_on_a_read_only_target_is_refused_before_the_confirmation_and_any_statement()
    {
        var f = await NewAsync(Rows("(1,'a')", "(2,'b')"), Rows("(1,'X')"), ConnectionEnvironment.Production, DatabaseDialect.ClickHouse);
        f.Vm.Source = new CompareEndpoint(f.Source, null);
        f.Vm.Target = new CompareEndpoint(f.Target, null);
        await f.Vm.TablesTask;
        f.Vm.SourceTable = f.Vm.SourceTables.Single();
        f.Vm.TargetTable = f.Vm.TargetTables.Single();
        await f.Vm.CompareCommand.ExecuteAsync(null);
        f.Vm.GenerateScriptCommand.Execute(null);
        Assert.True(f.Vm.ExecuteScriptCommand.CanExecute(null), f.Vm.FailureText);

        await f.Vm.ExecuteScriptCommand.ExecuteAsync(null);

        Assert.Equal(ReadOnlyEngine.Reason(DatabaseDialect.ClickHouse), f.Vm.ExecuteError);
        Assert.Empty(f.Dialogs.ProductionRequests);
        Assert.Equal("1=X", await TargetRowsAsync(f));
    }
}
