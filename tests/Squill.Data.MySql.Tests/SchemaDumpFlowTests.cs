using Squill.Core;
using Squill.Data.Tests.Scenarios;
using Xunit;

namespace Squill.Data.MySql.Tests;

public sealed class SchemaDumpFlowTests(MySqlFixture server) : IClassFixture<MySqlFixture>
{
    [Fact(Skip = DockerGate.SkipReason, SkipUnless = nameof(DockerGate.Enabled), SkipType = typeof(DockerGate))]
    public async Task DumpAndRestore_GivesTheSameSchemaAndRows()
    {
        var source = new ConnectionProfile(Guid.NewGuid(), "source", DatabaseDialect.MySql, server.Host, server.Port, MySqlFixture.Database, MySqlFixture.UserName, null, null);
        await SchemaDumpFlowScenario.RunAsync(
            new MySqlDatabaseProvider(), source, source with { Id = Guid.NewGuid(), Name = "target", Database = "squill_dump_target" }, MySqlFixture.Password, "create database squill_dump_target");
    }
}
