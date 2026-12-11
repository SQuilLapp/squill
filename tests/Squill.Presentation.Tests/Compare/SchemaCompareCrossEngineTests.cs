using Squill.Core;
using Squill.Data;
using Squill.Presentation.Compare;
using Squill.Presentation.Sessions;
using Squill.Presentation.Tests.Panels;
using Squill.Sql.Migration;
using Xunit;

namespace Squill.Presentation.Tests.Compare;

public sealed class SchemaCompareCrossEngineTests
{
    private static TableInfo Table(string weirdType) => new(null, "t", TableKind.Table,
        [new("id", "INTEGER", false, true, null), new("c", weirdType, true, false, null)], [], []);

    private sealed class FakeReader : IResultReader
    {
        public IReadOnlyList<ColumnInfo> Columns => [];
        public long RecordsAffected => -1;
        public ValueTask<object?[][]?> ReadBatchAsync(int maxRows, CancellationToken cancellationToken) => ValueTask.FromResult<object?[][]?>(null);
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class FakeConnection(SchemaSnapshot schema) : IDatabaseConnection
    {
        public List<string> Executed { get; } = [];
        public string ServerVersion => "x";

        public ValueTask<IResultReader> ExecuteAsync(string sql, IReadOnlyList<QueryParameter> parameters, CancellationToken cancellationToken)
        {
            Executed.Add(sql);
            return ValueTask.FromResult<IResultReader>(new FakeReader());
        }

        public ValueTask<IReadOnlyList<string>> ListDatabasesAsync(CancellationToken cancellationToken) => ValueTask.FromResult<IReadOnlyList<string>>([]);
        public ValueTask<SchemaSnapshot> ReadSchemaAsync(CancellationToken cancellationToken) => ValueTask.FromResult(schema);
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class Fixture
    {
        public Fixture(string columnType, ConnectionEnvironment targetEnvironment = ConnectionEnvironment.None, DatabaseDialect targetDialect = DatabaseDialect.PostgreSql, DatabaseDialect sourceDialect = DatabaseDialect.Sqlite)
        {
            var source = new SchemaSnapshot(null, [Table(columnType)]);
            var target = new SchemaSnapshot("public", []);
            TargetConnection = new FakeConnection(target);
            Source = new ConnectionSession(new ConnectionProfile(Guid.NewGuid(), "file", sourceDialect, null, null, null, null, ":memory:", null), new FakeConnection(source), source, null);
            Target = new ConnectionSession(new ConnectionProfile(Guid.NewGuid(), "pg", targetDialect, "h", 1, "pgdb", "u", null, null, targetEnvironment), TargetConnection, target, null);
            Vm = new SchemaCompareViewModel(() => [Source, Target], Dialogs, null);
            Vm.SelectSource(Source);
        }

        public FakeConnection TargetConnection { get; }
        public ConnectionSession Source { get; }
        public ConnectionSession Target { get; }
        public FakeDialogService Dialogs { get; } = new();
        public SchemaCompareViewModel Vm { get; }

        public async Task CompareAsync()
        {
            await Vm.CompareCommand.ExecuteAsync(null);
            await Vm.ScriptTask;
        }
    }

    [Fact]
    public async Task SqliteToPostgres_IsAllowed_AndComparesWithoutReviewWhenTheMappingIsExact()
    {
        var f = new Fixture("TEXT");

        Assert.Equal(f.Target, Assert.Single(f.Vm.Targets).Session);
        Assert.True(f.Vm.IsCrossEngine);
        await f.CompareAsync();

        Assert.Equal(CompareState.Ready, f.Vm.State);
        Assert.Empty(f.Vm.Review);
        Assert.Contains(f.Vm.CrossRows, r => r.Name == "t" && r.Item.Verdict == Squill.Core.Schema.CrossEngine.CrossEngineVerdict.OnlyInSource);
        Assert.Contains("CREATE TABLE", f.Vm.Script, StringComparison.Ordinal);
    }

    [Fact]
    public void OtherPairs_AreRefusedWithAMessage()
    {
        var f = new Fixture("TEXT", targetDialect: DatabaseDialect.MySql);
        f.Vm.Target = f.Vm.Sources.First(e => e.Session == f.Target);

        Assert.False(f.Vm.IsCrossEngine);
        Assert.NotEqual("", f.Vm.PairMessage);
        Assert.False(f.Vm.CompareCommand.CanExecute(null));
    }

    [Fact]
    public async Task LossyMapping_StopsAtTheReviewUntilAcceptedOrOverridden()
    {
        var f = new Fixture("FOO");

        await f.CompareAsync();

        Assert.Equal(CompareState.Reviewing, f.Vm.State);
        var row = Assert.Single(f.Vm.Review);
        Assert.Equal(("t", "c", "FOO", "text"), (row.Table, row.Column, row.SourceType, row.ProposedType));
        Assert.False(f.Vm.CompareCommand.CanExecute(null));

        row.Accept = true;
        Assert.True(f.Vm.CompareCommand.CanExecute(null));
        await f.CompareAsync();

        Assert.Equal(CompareState.Ready, f.Vm.State);
        Assert.Contains("text", f.Vm.Script, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Override_ChangesTheScript()
    {
        var f = new Fixture("FOO");
        await f.CompareAsync();
        f.Vm.Review[0].OverrideType = "uuid";
        Assert.True(f.Vm.CompareCommand.CanExecute(null));

        await f.CompareAsync();

        Assert.Equal(CompareState.Ready, f.Vm.State);
        Assert.Contains("uuid", f.Vm.Script, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Run_OnAProductionTarget_AsksTheConfirmationFirst()
    {
        var f = new Fixture("TEXT", ConnectionEnvironment.Production);
        await f.CompareAsync();
        f.Dialogs.ProductionResult = new(false, false);

        await f.Vm.ExecuteScriptCommand.ExecuteAsync(null);

        Assert.Single(f.Dialogs.ProductionRequests);
        Assert.Empty(f.TargetConnection.Executed);
    }

    [Fact]
    public void PostgresSourceWithAMySqlTarget_IsRefused()
    {
        var f = new Fixture("TEXT", targetDialect: DatabaseDialect.MySql, sourceDialect: DatabaseDialect.PostgreSql);
        f.Vm.Target = f.Vm.Sources.First(e => e.Session == f.Target);

        Assert.False(f.Vm.IsCrossEngine);
        Assert.NotEqual("", f.Vm.PairMessage);
    }

    [Fact]
    public async Task MySqlToPostgres_ReviewsLossesAndBuildsTheScriptThroughThePair()
    {
        var f = new Fixture("enum('a','b')", sourceDialect: DatabaseDialect.MySql);

        Assert.Equal(f.Target, Assert.Single(f.Vm.Targets).Session);
        Assert.True(f.Vm.IsCrossEngine);
        Assert.Equal("", f.Vm.PairMessage);
        await f.CompareAsync();

        Assert.Equal(CompareState.Reviewing, f.Vm.State);
        var row = Assert.Single(f.Vm.Review);
        Assert.Equal("enum('a','b')", row.SourceType);

        row.Accept = true;
        await f.CompareAsync();
        Assert.Equal(CompareState.Ready, f.Vm.State);
        Assert.Contains("CREATE TABLE", f.Vm.Script, StringComparison.Ordinal);

        f.Vm.Review[0].Accept = false;
        f.Vm.Review[0].OverrideType = "jsonb";
        await f.CompareAsync();
        Assert.Contains("jsonb", f.Vm.Script, StringComparison.Ordinal);
    }
}
