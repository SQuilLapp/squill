using System.Globalization;
using Squill.Core;
using Squill.Data;
using Squill.Presentation;
using Squill.Presentation.Sessions;
using Squill.Presentation.TestData;
using Squill.Sql.Ddl;
using Xunit;

namespace Squill.Data.Tests.Scenarios;

/// <summary>Fills a parent and a child table with generated rows through the real <c>ImportRunner</c> and checks keys, uniqueness and counts.</summary>
public static class TestDataScenario
{
    private const int Parents = 100;
    private const int Children = 10_000;
    private static CancellationToken Ct => CancellationToken.None;

    /// <summary>Runs the scenario against one engine.</summary>
    /// <param name="provider">The provider of the engine under test.</param>
    /// <param name="profile">Profile of an empty, writable database.</param>
    /// <param name="password">The password of the profile, or <c>null</c>.</param>
    /// <returns>A task that completes when every check passed.</returns>
    public static async Task RunAsync(IDatabaseProvider provider, ConnectionProfile profile, string? password)
    {
        var d = profile.Dialect;
        var registry = new ProviderRegistry();
        registry.Register(provider);
        var manager = new SessionManager(registry, new ScenarioProfileStore(password), new ScenarioTunnelFactory());
        var session = await manager.OpenAsync(profile, Ct);
        try
        {
            var schema = d switch { DatabaseDialect.Sqlite => "main", DatabaseDialect.PostgreSql => "public", DatabaseDialect.SqlServer => "dbo", _ => profile.Database };
            var parent = SqlQuoting.QualifiedName(schema, "gen_parent", d);
            var child = SqlQuoting.QualifiedName(schema, "gen_child", d);
            await ExecAsync(session, $"DROP TABLE IF EXISTS {child}");
            await ExecAsync(session, $"DROP TABLE IF EXISTS {parent}");
            await ExecAsync(session, $"CREATE TABLE {parent} (id int NOT NULL PRIMARY KEY, name varchar(40) NOT NULL)");
            await ExecAsync(session, $"CREATE TABLE {child} (id int NOT NULL PRIMARY KEY, parent_id int NOT NULL, email varchar(60) NOT NULL UNIQUE, note varchar(20) NULL, amount decimal(8,2) NULL, created date NULL, FOREIGN KEY (parent_id) REFERENCES gen_parent (id))");
            await session.RefreshSchemaAsync(Ct);

            await FillAsync(session, "gen_parent", Parents);
            await FillAsync(session, "gen_child", Children);

            Assert.Equal([Children.ToString(CultureInfo.InvariantCulture)], await QueryAsync(session, $"SELECT COUNT(*) FROM {child}"));
            Assert.Equal([Children.ToString(CultureInfo.InvariantCulture)], await QueryAsync(session, $"SELECT COUNT(DISTINCT email) FROM {child}"));
            Assert.Equal(["0"], await QueryAsync(session, $"SELECT COUNT(*) FROM {child} c LEFT JOIN {parent} p ON c.parent_id = p.id WHERE p.id IS NULL"));
            await ExecAsync(session, $"DROP TABLE {child}");
            await ExecAsync(session, $"DROP TABLE {parent}");
        }
        finally
        {
            await manager.CloseAsync(session);
        }
    }

    private static async Task FillAsync(ConnectionSession session, string name, int rows)
    {
        var table = session.Schema.Tables.First(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase));
        var vm = new TestDataViewModel(session, table, new Dialogs()) { RowCount = rows };
        await vm.GenerateAsync();
        Assert.True(vm.Error.Length == 0, vm.Error);
        Assert.Equal((rows, 0), ((int)vm.Result!.Inserted, (int)vm.Result.Rejected));
    }

    private static async Task ExecAsync(ConnectionSession session, string sql)
    {
        await using var reader = await session.Connection.ExecuteAsync(sql, [], Ct);
        await reader.ReadAllAsync(10, Ct);
    }

    private static async Task<string[]> QueryAsync(ConnectionSession session, string sql)
    {
        await using var reader = await session.Connection.ExecuteAsync(sql, [], Ct);
        var rows = await reader.ReadAllAsync(100, Ct);
        return [.. rows.Select(r => string.Join('|', r.Select(c => Convert.ToString(c, CultureInfo.InvariantCulture))))];
    }

    private sealed class Dialogs : IDialogService
    {
        public ValueTask<bool> ConfirmSshHostKeyAsync(Squill.Platform.Ssh.SshHostKeyRequest request) => ValueTask.FromResult(false);

        public ValueTask<Squill.Presentation.Safety.ProductionConfirmationResult> ConfirmProductionAsync(Squill.Presentation.Safety.ProductionConfirmationRequest request) =>
            ValueTask.FromResult(new Squill.Presentation.Safety.ProductionConfirmationResult(true, false));

        public ValueTask<Squill.Presentation.Safety.TransactionChoice> AskTransactionAsync(Squill.Presentation.Safety.TransactionCloseRequest request) =>
            ValueTask.FromResult(Squill.Presentation.Safety.TransactionChoice.Rollback);

        public ValueTask<bool> ConfirmAsync(string title, string message) => ValueTask.FromResult(true);

        public ValueTask<string?> PromptAsync(string title, string message, string? initial) => ValueTask.FromResult(initial);

        public ValueTask<string?> PickSaveFileAsync(string suggestedName, string extension) => ValueTask.FromResult<string?>(null);

        public ValueTask ShowErrorAsync(string title, string message) => ValueTask.CompletedTask;
    }
}
