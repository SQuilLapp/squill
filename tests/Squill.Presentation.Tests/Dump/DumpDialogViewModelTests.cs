using Microsoft.Data.Sqlite;
using Squill.Core;
using Squill.Data;
using Squill.Data.Sqlite;
using Squill.Presentation.Dump;
using Squill.Presentation.Restore;
using Squill.Presentation.Sessions;
using Xunit;

namespace Squill.Presentation.Tests.Dump;

public sealed class DumpDialogViewModelTests : IAsyncDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"squill-dumpvm-{Guid.NewGuid():N}");
    private readonly List<IAsyncDisposable> _open = [];
    private readonly FakeDialogService _dialogs = new();

    public DumpDialogViewModelTests() => Directory.CreateDirectory(_dir);

    public async ValueTask DisposeAsync()
    {
        foreach (var d in _open)
            await d.DisposeAsync();
        SqliteConnection.ClearAllPools();
        Directory.Delete(_dir, true);
    }

    private async Task<ConnectionSession> OpenAsync()
    {
        var profile = new ConnectionProfile(Guid.NewGuid(), "src", DatabaseDialect.Sqlite, null, null, null, null, Path.Combine(_dir, "src.db"), null, ConnectionEnvironment.None);
        var connection = await new SqliteDatabaseProvider().OpenAsync(profile, null, Ct);
        foreach (var sql in new[] { "create table a (id integer primary key, v text)", "create table b (id integer primary key)", "insert into a values (1, 'x')", "insert into b values (7)" })
        {
            await using var r = await connection.ExecuteAsync(sql, [], Ct);
            await r.ReadAllAsync(10, Ct);
        }

        var session = new ConnectionSession(profile, connection, await connection.ReadSchemaAsync(Ct), null);
        _open.Add(session);
        return session;
    }

    private DumpDialogViewModel New(ConnectionSession session, DumpScope scope) =>
        new(session, scope, _dialogs, (_, _) => ValueTask.FromResult<string?>(null), _ => null);

    [Fact]
    public async Task GeneratedDump_WritesSelectedTablesWithData()
    {
        var vm = New(await OpenAsync(), new DumpScope(null, null, false));
        vm.Tables.Single(t => t.Table.Name == "b").IsSelected = false;
        vm.IncludeData = true;
        vm.FilePath = Path.Combine(_dir, "out.sql");

        await vm.StartAsync();

        var text = await File.ReadAllTextAsync(vm.FilePath, Ct);
        Assert.Contains("CREATE TABLE", text);
        Assert.Contains("\"a\"", text);
        Assert.DoesNotContain("\"b\"", text);
        Assert.Contains("INSERT INTO", text);
        Assert.Contains("a", vm.Log);
        Assert.False(vm.IsRunning);
    }

    [Fact]
    public async Task ExportDdl_OffersOnlyTheGeneratedDumpAndWritesNoData()
    {
        var session = await OpenAsync();
        var table = session.Schema.Tables.Single(t => t.Name == "a");
        var vm = New(session, new DumpScope(table.Schema, table, true));

        Assert.Single(vm.Methods);
        Assert.Equal(BackupMethod.GeneratedDump, vm.Method.Method);
        Assert.Single(vm.Tables);
        Assert.False(vm.IncludeData);
        vm.FilePath = Path.Combine(_dir, "ddl.sql");
        await vm.StartAsync();

        var text = await File.ReadAllTextAsync(vm.FilePath, Ct);
        Assert.Contains("CREATE TABLE", text);
        Assert.DoesNotContain("INSERT INTO", text);
    }

    [Fact]
    public async Task SqliteStatement_CopiesTheDatabaseWithVacuumInto()
    {
        var vm = New(await OpenAsync(), new DumpScope(null, null, false));
        vm.MethodIndex = vm.Methods.ToList().FindIndex(m => m.Method == BackupMethod.Statement);
        Assert.False(vm.ShowsGeneratedOptions);
        vm.FilePath = Path.Combine(_dir, "copy.db");

        await vm.StartAsync();

        Assert.True(File.Exists(vm.FilePath), vm.Status);
        Assert.Contains("VACUUM INTO", vm.Log);
    }

    [Fact]
    public async Task ExistingFile_IsKeptWhenReplacementIsDeclined()
    {
        var vm = New(await OpenAsync(), new DumpScope(null, null, false));
        vm.FilePath = Path.Combine(_dir, "keep.sql");
        await File.WriteAllTextAsync(vm.FilePath, "old", Ct);
        _dialogs.ConfirmResult = false;

        await vm.StartAsync();

        Assert.Equal("old", await File.ReadAllTextAsync(vm.FilePath, Ct));
        Assert.Single(_dialogs.Confirms);
    }

    [Fact]
    public async Task NoFile_SaysSoAndRunsNothing()
    {
        var vm = New(await OpenAsync(), new DumpScope(null, null, false));
        await vm.StartAsync();
        Assert.NotEmpty(vm.Status);
        Assert.Empty(vm.Log);
    }

    [Fact]
    public async Task Cancel_ClosesTheDialogWhenNothingRuns()
    {
        var vm = New(await OpenAsync(), new DumpScope(null, null, false));
        var closed = 0;
        vm.CloseRequested += _ => closed++;
        vm.CancelCommand.Execute(null);
        Assert.Equal(1, closed);
    }

    [Fact]
    public async Task SchemaScope_ListsOnlyThatSchemasTables()
    {
        var session = await OpenAsync();
        var vm = New(session, new DumpScope("nope", null, false));
        Assert.Empty(vm.Tables);
    }
}
