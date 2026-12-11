using System.Globalization;
using Squill.Core;
using Squill.Data;
using Squill.Platform.Settings;
using Squill.Platform.Storage;
using Squill.Presentation;
using Squill.Presentation.Editor;
using Squill.Presentation.Query;
using Squill.Presentation.Sessions;
using Squill.Sql.Ddl;
using Xunit;

namespace Squill.Data.Tests.Scenarios;

/// <summary>Follows single and composite foreign keys, in both directions, through the real view models on a live connection: the bound value must have the column type (PostgreSQL refuses <c>integer = text</c>).</summary>
public static class ForeignKeyFollowScenario
{
    private static CancellationToken Ct => CancellationToken.None;

    /// <summary>Runs every case against one engine.</summary>
    /// <param name="provider">The provider of the engine under test.</param>
    /// <param name="profile">Profile of an empty, writable database.</param>
    /// <param name="password">The password of the profile, or <c>null</c>.</param>
    public static async Task RunAsync(IDatabaseProvider provider, ConnectionProfile profile, string? password)
    {
        var registry = new ProviderRegistry();
        registry.Register(provider);
        var manager = new SessionManager(registry, new ScenarioProfileStore(password), new ScenarioTunnelFactory());
        var session = await manager.OpenAsync(profile, Ct);
        try
        {
            foreach (var sql in new[]
            {
                "drop table if exists ff_child",
                "drop table if exists ff_cparent",
                "drop table if exists ff_parent",
                "create table ff_parent (id integer primary key, name varchar(20))",
                "create table ff_cparent (a integer, b integer, primary key (a, b))",
                "create table ff_child (id integer primary key, parent_id integer, a integer, b integer, foreign key (parent_id) references ff_parent (id), foreign key (a, b) references ff_cparent (a, b))",
                "insert into ff_parent (id, name) values (7, 'seven')",
                "insert into ff_cparent (a, b) values (3, 4)",
                "insert into ff_child (id, parent_id, a, b) values (11, 7, 3, 4)",
            })
                await ExecAsync(session, sql);
            await session.RefreshSchemaAsync(Ct);
            var schema = profile.Dialect switch { DatabaseDialect.PostgreSql => "public", DatabaseDialect.SqlServer => "dbo", _ => profile.Database };

            var editor = new StubSqlEditor();
            var tab = new QueryTabViewModel(session, editor, new History(), new ScenarioSettings(), new ImmediateDispatcher(), new Dialogs());
            var child = await RunAsync(tab, editor, $"select * from {SqlQuoting.QualifiedName(schema, "ff_child", profile.Dialect)}");
            var single = Assert.Single(child.ForeignKeysAt(1));
            var composite = Assert.Single(child.ForeignKeysAt(2));
            await AssertOneRowAsync(session, Follow(child, new KeyJump(0, single), false), "seven");
            await AssertOneRowAsync(session, Follow(child, new KeyJump(0, composite), false), "3");

            var parent = await RunAsync(tab, editor, $"select * from {SqlQuoting.QualifiedName(schema, "ff_parent", profile.Dialect)}");
            var reference = parent.ReferencingTables(0).Single(r => r.Child.Name == "ff_child");
            await AssertOneRowAsync(session, Follow(parent, new KeyJump(0, reference.Key, reference.Child), true), "11");
        }
        finally
        {
            foreach (var sql in new[] { "drop table if exists ff_child", "drop table if exists ff_cparent", "drop table if exists ff_parent" })
                await ExecAsync(session, sql);
            await manager.CloseAsync(session);
        }
    }

    private static async Task ExecAsync(ConnectionSession session, string sql)
    {
        await using var reader = await session.Connection.ExecuteAsync(sql, [], Ct);
        await reader.ReadAllAsync(10, Ct);
    }

    private static async Task<ResultViewModel> RunAsync(QueryTabViewModel tab, StubSqlEditor editor, string sql)
    {
        editor.Text = sql;
        await tab.RunCommand.ExecuteAsync(null);
        return tab.Results[0];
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

    // Runs the request like WorkspaceViewModel.FollowOnAsync: a new tab with the preset values.
    private static async Task AssertOneRowAsync(ConnectionSession session, FollowRequest request, string expected)
    {
        var tab = new QueryTabViewModel(session, new StubSqlEditor { Text = request.Sql }, new History(), new ScenarioSettings(), new ImmediateDispatcher(), new Dialogs())
        {
            PresetValues = request.Values.ToDictionary(v => v.Name),
        };
        await tab.RunCommand.ExecuteAsync(null);
        var result = Assert.Single(tab.Results);
        Assert.True(result.Grid is not null, result.Text);
        Assert.Equal(1, result.Grid!.RowCount);
        Assert.Contains(Enumerable.Range(0, result.Grid.Columns.Count), c => Convert.ToString(result.Grid.GetCell(0, c), CultureInfo.InvariantCulture) == expected);
    }

    private sealed class History : IQueryHistoryStore
    {
        public ValueTask AppendAsync(HistoryEntry e, CancellationToken ct) => ValueTask.CompletedTask;

        public ValueTask<IReadOnlyList<HistoryEntry>> ListAsync(int max, CancellationToken ct) => ValueTask.FromResult<IReadOnlyList<HistoryEntry>>([]);

        public ValueTask ClearAsync(CancellationToken ct) => ValueTask.CompletedTask;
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
