using Squill.Core;
using Squill.Core.Schema.Compare;
using Squill.Data;
using Squill.Presentation.Dump;
using Squill.Presentation.Sessions;
using Squill.Sql.Statements;
using Squill.Sql.Transactions;
using Xunit;

namespace Squill.Data.Tests.Scenarios;

/// <summary>Dumps a schema with its data from one live database, restores the file into a second empty one, and finds no difference in schema or rows.</summary>
public static class SchemaDumpFlowScenario
{
    private static async Task<List<object?[]>> RunAsync(IDatabaseConnection connection, string sql)
    {
        await using var reader = await connection.ExecuteAsync(sql, [], CancellationToken.None);
        return await reader.ReadAllAsync(1000, CancellationToken.None);
    }

    /// <summary>Runs the scenario.</summary>
    /// <param name="provider">The provider of the engine under test.</param>
    /// <param name="source">Profile of an empty, writable database that gets the tables.</param>
    /// <param name="target">Profile of a second empty, writable database that receives the dump.</param>
    /// <param name="password">The password of both profiles, or <c>null</c>.</param>
    /// <param name="createTargetSql">A statement run through <paramref name="source"/> that creates the target database; <c>null</c> when it already exists.</param>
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
        var path = Path.Combine(Path.GetTempPath(), $"squill-dump-{Guid.NewGuid():N}.sql");
        try
        {
            await RunAsync(sourceSession.Connection, "create table sd_parent (id integer primary key, name varchar(50) not null)");
            await RunAsync(sourceSession.Connection, "create table sd_child (id integer primary key, parent_id integer, note varchar(50), constraint fk_sd_child foreign key (parent_id) references sd_parent (id))");
            await RunAsync(sourceSession.Connection, "insert into sd_parent (id, name) values (1, 'it''s'), (2, 'two')");
            await RunAsync(sourceSession.Connection, "insert into sd_child (id, parent_id, note) values (1, 1, null), (2, 2, 'hello')");
            await RunAsync(sourceSession.Connection, "create view sd_view as select id, name from sd_parent");
            await sourceSession.RefreshSchemaAsync(CancellationToken.None);

            await SchemaDumpWriter.WriteAsync(path, sourceSession.Connection, source.Dialect, sourceSession.Schema, new DumpOptions { IncludeData = true }, null, CancellationToken.None);

            var script = await File.ReadAllTextAsync(path);
            foreach (var span in SqlStatementSplitter.Split(script, target.Dialect))
            {
                var text = script.Substring(span.Start, span.Length);
                if (StatementClassifier.Classify(text, target.Dialect).Kind != StatementKind.Empty)
                    await RunAsync(targetSession.Connection, text);
            }

            await targetSession.RefreshSchemaAsync(CancellationToken.None);
            var (a, b) = SchemaComparer.AlignDefaultSchemas(sourceSession.Schema, targetSession.Schema);
            // MySQL stores each view body with its own database name, so the view is checked by behavior below instead.
            var differences = SchemaComparer.Compare(a, b).Differences.Where(d => d.Name != "sd_view").ToList();
            Assert.Empty(differences);
            foreach (var sql in new[] { "select id, name from sd_parent order by id", "select id, parent_id, note from sd_child order by id" })
            {
                var expected = (await RunAsync(sourceSession.Connection, sql)).Select(r => string.Join("|", r));
                var actual = (await RunAsync(targetSession.Connection, sql)).Select(r => string.Join("|", r));
                Assert.Equal(expected, actual);
            }

            // The restored view must read the target's own tables, not the source database's.
            await RunAsync(targetSession.Connection, "insert into sd_parent (id, name) values (3, 'target only')");
            Assert.Contains("target only", (await RunAsync(targetSession.Connection, "select id, name from sd_view order by id")).Select(r => string.Join("|", r)).Last());
        }
        finally
        {
            File.Delete(path);
            await manager.CloseAsync(targetSession);
            await manager.CloseAsync(sourceSession);
        }
    }
}
