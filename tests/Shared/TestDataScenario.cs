using System.Globalization;
using Squill.Core;
using Squill.Data;
using Squill.Presentation;
using Squill.Presentation.Sessions;
using Squill.Presentation.TestData;
using Squill.Sql.Ddl;
using Xunit;
using static Squill.Data.Tests.Scenarios.ScenarioSessions;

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
        var (manager, session) = await ScenarioSessions.OpenAsync(provider, profile, password);
        try
        {
            var schema = ScenarioSessions.SchemaOf(profile);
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
        var vm = new TestDataViewModel(session, table, new ScenarioDialogs()) { RowCount = rows };
        await vm.GenerateAsync();
        Assert.True(vm.Error.Length == 0, vm.Error);
        Assert.Equal((rows, 0), ((int)vm.Result!.Inserted, (int)vm.Result.Rejected));
    }



}
