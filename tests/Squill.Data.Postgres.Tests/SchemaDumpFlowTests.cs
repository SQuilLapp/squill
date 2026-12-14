using Squill.Core;
using Squill.Data.Tests.Scenarios;
using Xunit;

namespace Squill.Data.Postgres.Tests;

public sealed class SchemaDumpFlowTests(PostgresFixture server) : IClassFixture<PostgresFixture>
{
    [Fact(Skip = DockerGate.SkipReason, SkipUnless = nameof(DockerGate.Enabled), SkipType = typeof(DockerGate))]
    public async Task DumpAndRestore_GivesTheSameSchemaAndRows()
    {
        var source = new ConnectionProfile(Guid.NewGuid(), "source", DatabaseDialect.PostgreSql, server.Host, server.Port, PostgresFixture.Database, PostgresFixture.UserName, null, null);
        await SchemaDumpFlowScenario.RunAsync(
            new PostgresDatabaseProvider(), source, source with { Id = Guid.NewGuid(), Name = "target", Database = "squill_dump_target" }, PostgresFixture.Password, "create database squill_dump_target");
    }
}
