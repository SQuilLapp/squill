using Squill.Core;
using Squill.Data.Tests.Scenarios;
using Xunit;

namespace Squill.Data.ClickHouse.Tests;

public sealed class QueryFlowTests(ClickHouseFixture server) : IClassFixture<ClickHouseFixture>
{
    [Fact(Skip = DockerGate.SkipReason, SkipUnless = nameof(DockerGate.Enabled), SkipType = typeof(DockerGate))]
    public async Task QueryTabFlowsWorkOnClickHouse() =>
        await QueryFlowScenario.RunAsync(
            new ClickHouseDatabaseProvider(),
            server.Profile() with { Database = "default" },
            ClickHouseFixture.Password,
            new QueryFlowSpec(
                "SELECT number FROM system.numbers LIMIT 100000",
                "SELECT sleepEachRow(1) FROM system.numbers LIMIT 30 SETTINGS max_block_size = 1, function_sleep_max_microseconds_per_block = 100000000",
                "@",
                null,
                "select * from qf_",
                "qf_t"));
}
