using Squill.Core;
using Squill.Core.Data.Compare;
using Squill.Data;
using Squill.Presentation;
using Squill.Presentation.Compare;
using Squill.Presentation.Query;
using Squill.Presentation.Safety;
using Squill.Presentation.Sessions;
using Xunit;

namespace Squill.Data.Tests.Scenarios;

/// <summary>
/// What a user does in the data compare tab, through the real view-model, the real provider and two live databases: compare two tables,
/// generate the sync script, run it on the target, and find nothing left to compare.
/// </summary>
public static class DataCompareFlowScenario
{
    private static async Task RunAsync(IDatabaseConnection connection, string sql)
    {
        await using var reader = await connection.ExecuteAsync(sql, [], CancellationToken.None);
        await reader.ReadAllAsync(100, CancellationToken.None);
    }

    /// <summary>Runs the scenario.</summary>
    /// <param name="provider">The provider of the engine under test.</param>
    /// <param name="source">Profile of an empty, writable database: the desired state.</param>
    /// <param name="target">Profile of a second empty, writable database: the one the script changes.</param>
    /// <param name="password">The password of both profiles, or <c>null</c>.</param>
    /// <param name="createTargetSql">A statement run through <paramref name="source"/> that creates the target database; <c>null</c> when it already exists (SQLite creates its file).</param>
    public static async Task RunAsync(IDatabaseProvider provider, ConnectionProfile source, ConnectionProfile target, string? password, string? createTargetSql)
    {
        if (createTargetSql is not null)
        {
            await using var admin = await provider.OpenAsync(source, password, CancellationToken.None);
            await RunAsync(admin, createTargetSql);
        }

        var registry = new ProviderRegistry();
        registry.Register(provider);
        var manager = new SessionManager(registry, new ScenarioProfileStore(password), new ScenarioTunnelFactory());
        var sourceSession = await manager.OpenAsync(source, CancellationToken.None);
        var targetSession = await manager.OpenAsync(target, CancellationToken.None);
        try
        {
            foreach (var session in new[] { sourceSession, targetSession })
                await RunAsync(session.Connection, "create table dc_t (id integer primary key, name varchar(50))");
            await RunAsync(sourceSession.Connection, "insert into dc_t (id, name) values (1, 'a'), (2, 'b'), (3, 'c')");
            await RunAsync(targetSession.Connection, "insert into dc_t (id, name) values (1, 'a'), (2, 'X'), (4, 'd')");
            await sourceSession.RefreshSchemaAsync(CancellationToken.None);
            await targetSession.RefreshSchemaAsync(CancellationToken.None);

            using var vm = new DataCompareViewModel(() => [sourceSession, targetSession], new Dialogs());
            vm.SelectSource(sourceSession, "dc_t");
            await vm.TablesTask;
            Assert.Equal(targetSession, vm.Target?.Session);

            await vm.CompareCommand.ExecuteAsync(null);
            Assert.True(vm.State == CompareState.Ready, vm.FailureText);
            Assert.Equal(
                [RowDifferenceKind.OnlyInSource, RowDifferenceKind.OnlyInTarget, RowDifferenceKind.Changed],
                vm.Items.Select(i => i.Kind).Order());
            Assert.Equal(1, vm.Summary!.Identical);

            vm.GenerateScriptCommand.Execute(null);
            Assert.Equal(3, vm.ScriptChangeCount);
            await vm.ExecuteScriptCommand.ExecuteAsync(null);

            Assert.True(vm.ExecuteError.Length == 0, vm.ExecuteError);
            Assert.Equal(CompareState.Ready, vm.State);
            Assert.Empty(vm.Items);
            Assert.Equal(3, vm.Summary!.Identical);
        }
        finally
        {
            await manager.CloseAsync(targetSession);
            await manager.CloseAsync(sourceSession);
        }
    }

    private sealed class Dialogs : IDialogService
    {
        public ValueTask<bool> ConfirmSshHostKeyAsync(Squill.Platform.Ssh.SshHostKeyRequest request) => ValueTask.FromResult(false);

        public ValueTask<ProductionConfirmationResult> ConfirmProductionAsync(ProductionConfirmationRequest request) =>
            ValueTask.FromResult(new ProductionConfirmationResult(true, false));

        public ValueTask<TransactionChoice> AskTransactionAsync(TransactionCloseRequest request) => ValueTask.FromResult(TransactionChoice.Rollback);

        public ValueTask<bool> ConfirmAsync(string title, string message) => ValueTask.FromResult(true);

        public ValueTask<string?> PromptAsync(string title, string message, string? initial) => ValueTask.FromResult(initial);

        public ValueTask<string?> PickSaveFileAsync(string suggestedName, string extension) => ValueTask.FromResult<string?>(null);

        public ValueTask ShowErrorAsync(string title, string message) => ValueTask.FromException(new InvalidOperationException($"{title}: {message}"));
    }
}
