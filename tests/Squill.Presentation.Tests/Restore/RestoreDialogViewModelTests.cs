using Squill.Core;
using Squill.Data;
using Squill.Platform.NativeTools;
using Squill.Presentation.Restore;
using Squill.Presentation.Sessions;
using Xunit;

namespace Squill.Presentation.Tests.Restore;

public sealed class RestoreDialogViewModelTests : IAsyncDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"squill-restorevm-{Guid.NewGuid():N}");
    private readonly FakeDialogService _dialogs = new();

    public RestoreDialogViewModelTests() => Directory.CreateDirectory(_dir);

    public ValueTask DisposeAsync()
    {
        Directory.Delete(_dir, true);
        return ValueTask.CompletedTask;
    }

    private sealed class RecordingConnection : IDatabaseConnection
    {
        public List<string> Statements { get; } = [];

        public string ServerVersion => "16.1";

        public ValueTask<IResultReader> ExecuteAsync(string sql, IReadOnlyList<QueryParameter> parameters, CancellationToken cancellationToken)
        {
            Statements.Add(sql);
            throw new NotSupportedException();
        }

        public ValueTask<SchemaSnapshot> ReadSchemaAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<IReadOnlyList<string>> ListDatabasesAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private static ConnectionSession Session(DatabaseDialect dialect, ConnectionEnvironment env, RecordingConnection connection) =>
        new(new ConnectionProfile(Guid.NewGuid(), "p", dialect, "h", 1, "db", "u", null, null, env), connection, SchemaSnapshot.Empty, null);

    private RestoreDialogViewModel New(ConnectionSession session, List<string> opened, Func<string, string?>? find = null) =>
        new(session, _dialogs, (_, _) => ValueTask.FromResult<string?>(null), (path, _) =>
        {
            opened.Add(path);
            return Task.CompletedTask;
        }, find ?? (_ => null));

    private string Write(string name)
    {
        var path = Path.Combine(_dir, name);
        File.WriteAllText(path, "select 1;");
        return path;
    }

    [Fact]
    public async Task Script_OpensTheFileInAQueryTabAndCloses()
    {
        var opened = new List<string>();
        var vm = New(Session(DatabaseDialect.Sqlite, ConnectionEnvironment.None, new RecordingConnection()), opened);
        var closed = 0;
        vm.CloseRequested += _ => closed++;
        vm.FilePath = Write("a.sql");

        await vm.StartAsync();

        Assert.Equal([vm.FilePath], opened);
        Assert.Equal(1, closed);
        Assert.Empty(_dialogs.ProductionRequests); // the script runner asks when the script runs
    }

    [Fact]
    public async Task MissingFile_IsReportedAndNothingRuns()
    {
        var opened = new List<string>();
        var vm = New(Session(DatabaseDialect.Sqlite, ConnectionEnvironment.None, new RecordingConnection()), opened);
        vm.FilePath = Path.Combine(_dir, "nope.sql");
        await vm.StartAsync();
        Assert.Empty(opened);
        Assert.Contains("nope.sql", vm.Status);
    }

    [Fact]
    public void PostgreSql_WithoutTool_ListsTheToolAsUnavailable()
    {
        var vm = New(Session(DatabaseDialect.PostgreSql, ConnectionEnvironment.None, new RecordingConnection()), []);
        Assert.Equal(2, vm.Methods.Count);
        Assert.False(vm.Methods[1].Available);
        vm.MethodIndex = 1;
        Assert.False(vm.StartCommand.CanExecute(null));
        Assert.NotEmpty(vm.Notice);
    }

    [Fact]
    public async Task SqlServerRestore_OnProduction_AsksTheConfirmationAndStopsWhenDeclined()
    {
        var connection = new RecordingConnection();
        var vm = New(Session(DatabaseDialect.SqlServer, ConnectionEnvironment.Production, connection), []);
        vm.MethodIndex = 1;
        vm.FilePath = "C:\\server\\db.bak";
        _dialogs.ProductionResult = new(false, false);

        await vm.StartAsync();

        Assert.Single(_dialogs.ProductionRequests);
        Assert.Empty(connection.Statements);
        Assert.False(vm.IsRunning);
    }

    [Fact]
    public async Task SqlServerRestore_RunsTheStatementOnceConfirmed()
    {
        var connection = new RecordingConnection();
        var vm = New(Session(DatabaseDialect.SqlServer, ConnectionEnvironment.Production, connection), []);
        vm.MethodIndex = 1;
        vm.FilePath = "C:\\server\\db.bak";

        await vm.StartAsync();

        Assert.Single(_dialogs.ProductionRequests);
        Assert.StartsWith("RESTORE DATABASE", Assert.Single(connection.Statements));
    }

    [Theory]
    [InlineData(BackupFormat.Custom)]
    [InlineData(BackupFormat.PlainSql)]
    public void ClickHouse_has_no_restore_tool(BackupFormat format) =>
        Assert.Null(NativeBackupTools.ToolName(DatabaseDialect.ClickHouse, format, true));
}
