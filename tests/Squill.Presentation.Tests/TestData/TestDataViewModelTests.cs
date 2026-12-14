using Squill.Core;
using Squill.Data;
using Squill.Presentation.Import;
using Squill.Presentation.Sessions;
using Squill.Presentation.TestData;
using Xunit;

namespace Squill.Presentation.Tests.TestData;

public sealed class TestDataViewModelTests
{
    private static readonly TableInfo Parent = new(null, "customers", TableKind.Table, [new("id", "int", false, true, null)], [], []);
    private static readonly TableInfo Child = new(null, "orders", TableKind.Table,
        [new("id", "int", false, true, null, IsAutoIncrement: true), new("customer_id", "int", false, false, null), new("note", "varchar(20)", true, false, null)],
        [], [new ForeignKeyInfo("fk_c", ["customer_id"], null, "customers", ["id"])]);

    private sealed class Reader(object?[][]? rows) : IResultReader
    {
        private object?[][]? _rows = rows;
        public IReadOnlyList<ColumnInfo> Columns => [];
        public long RecordsAffected => 1;

        public ValueTask<object?[][]?> ReadBatchAsync(int maxRows, CancellationToken cancellationToken)
        {
            var rows = _rows;
            _rows = null;
            return ValueTask.FromResult(rows);
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class Conn(params int[] parentKeys) : IDatabaseConnection
    {
        public List<string> Sql { get; } = [];
        public int InsertedParameters { get; private set; }
        public string ServerVersion => "1";
        public IEnumerable<string> Inserts => Sql.Where(s => s.StartsWith("INSERT", StringComparison.Ordinal));

        public ValueTask<IResultReader> ExecuteAsync(string sql, IReadOnlyList<QueryParameter> parameters, CancellationToken cancellationToken)
        {
            Sql.Add(sql);
            if (sql.StartsWith("INSERT", StringComparison.Ordinal))
                InsertedParameters += parameters.Count;
            return ValueTask.FromResult<IResultReader>(new Reader(sql.StartsWith("SELECT", StringComparison.Ordinal) ? [.. parentKeys.Select(k => new object?[] { k })] : null));
        }

        public ValueTask<IReadOnlyList<string>> ListDatabasesAsync(CancellationToken cancellationToken) => ValueTask.FromResult<IReadOnlyList<string>>([]);
        public ValueTask<SchemaSnapshot> ReadSchemaAsync(CancellationToken cancellationToken) => ValueTask.FromResult(SchemaSnapshot.Empty);
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private static ConnectionSession Session(Conn c, ConnectionEnvironment env = ConnectionEnvironment.None) =>
        new(new ConnectionProfile(Guid.NewGuid(), "dev", DatabaseDialect.PostgreSql, "h", 1, "db", "u", null, null, env), c, SchemaSnapshot.Empty, null);

    [Fact]
    public async Task Preview_showsTenRowsWithParentKeysAndWithoutTheIdentityColumn()
    {
        var vm = new TestDataViewModel(Session(new Conn(5, 6)), Child, new FakeDialogService());
        await vm.RefreshPreviewAsync();
        Assert.Equal(string.Empty, vm.Error);
        Assert.Equal(["customer_id", "note"], vm.PreviewHeaders);
        Assert.Equal(10, vm.PreviewRows.Count);
        Assert.All(vm.PreviewRows, r => Assert.True(r[0] is "5" or "6"));
    }

    [Fact]
    public async Task Generate_emptyParent_reportsAnErrorBeforeRunning()
    {
        var c = new Conn();
        var vm = new TestDataViewModel(Session(c), Child, new FakeDialogService());
        await vm.GenerateAsync();
        Assert.Contains("customers", vm.Error, StringComparison.Ordinal);
        Assert.Empty(c.Inserts);
        Assert.False(vm.IsRunning);
    }

    [Fact]
    public void RowCount_isClampedToTheSupportedRange()
    {
        var vm = new TestDataViewModel(Session(new Conn()), Parent, new FakeDialogService()) { RowCount = 0 };
        Assert.Equal(1, vm.RowCount);
        vm.RowCount = 5_000_000;
        Assert.Equal(TestDataViewModel.MaxRows, vm.RowCount);
    }

    [Fact]
    public async Task Generate_insertsTheRowsThroughTheImportRunnerInBatches()
    {
        var c = new Conn(1, 2, 3);
        var vm = new TestDataViewModel(Session(c), Child, new FakeDialogService()) { RowCount = 2500 };
        await vm.GenerateAsync();
        Assert.Equal(ImportOutcome.Completed, vm.Result!.Completed);
        Assert.Equal(2500, vm.Inserted);
        Assert.Equal(2500 * 2, c.InsertedParameters);
        Assert.Equal(3, c.Inserts.Count());
        Assert.Contains("\"orders\"", c.Inserts.First(), StringComparison.Ordinal);
        Assert.DoesNotContain("\"id\"", c.Inserts.First(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Generate_disabledColumnIsNotWritten()
    {
        var c = new Conn(1);
        var vm = new TestDataViewModel(Session(c), Child, new FakeDialogService()) { RowCount = 3 };
        vm.Columns.First(x => x.Column.Name == "note").Enabled = false;
        await vm.GenerateAsync();
        Assert.DoesNotContain("\"note\"", c.Inserts.First(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Generate_onProduction_asksTheConfirmationFirst()
    {
        var c = new Conn(1);
        var dialogs = new FakeDialogService();
        var vm = new TestDataViewModel(Session(c, ConnectionEnvironment.Production), Child, dialogs) { RowCount = 5 };
        await vm.GenerateAsync();
        Assert.Single(dialogs.ProductionRequests);
    }

    [Fact]
    public void Labels_haveOneGeneratorNamePerKindAndATitleWithTheTable()
    {
        var vm = new TestDataViewModel(Session(new Conn()), Parent, new FakeDialogService());
        Assert.Equal(Enum.GetValues<TestDataKind>().Length, TestDataViewModel.KindLabels().Count);
        Assert.Contains("customers", vm.Title, StringComparison.Ordinal);
        Assert.Equal("dev", vm.ConnectionName);
    }
}
