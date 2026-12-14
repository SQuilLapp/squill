using Squill.Core;
using Squill.Data.Tests.Scenarios;
using Xunit;

namespace Squill.Data.Postgres.Tests;

public sealed class DataCompareFlowTests(PostgresFixture server) : IClassFixture<PostgresFixture>
{
    [Fact(Skip = DockerGate.SkipReason, SkipUnless = nameof(DockerGate.Enabled), SkipType = typeof(DockerGate))]
    public async Task SyncScript_MakesTheTargetEqual()
    {
        var source = new ConnectionProfile(Guid.NewGuid(), "source", DatabaseDialect.PostgreSql, server.Host, server.Port, PostgresFixture.Database, PostgresFixture.UserName, null, null);
        await DataCompareFlowScenario.RunAsync(
            new PostgresDatabaseProvider(), source, source with { Id = Guid.NewGuid(), Name = "target", Database = "squill_dcmp_target" }, PostgresFixture.Password, "create database squill_dcmp_target");
    }
}
