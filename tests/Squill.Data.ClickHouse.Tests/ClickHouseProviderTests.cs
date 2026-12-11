using Squill.Core;
using Squill.Data;
using Xunit;

namespace Squill.Data.ClickHouse.Tests;

public sealed class ClickHouseProviderTests(ClickHouseFixture server) : IClassFixture<ClickHouseFixture>
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void Provider_ReportsDialectAndDefaultPort()
    {
        Assert.Equal(DatabaseDialect.ClickHouse, new ClickHouseDatabaseProvider().Dialect);
        Assert.Equal(8123, ClickHouseDatabaseProvider.DefaultPort);
    }

    [Fact]
    public async Task OpenAsync_WithoutHost_IsRefusedBeforeAnyNetworkCall()
    {
        var profile = new ConnectionProfile(Guid.NewGuid(), "ch", DatabaseDialect.ClickHouse, null, null, null, "u", null, null);

        await Assert.ThrowsAsync<ArgumentException>(async () => await new ClickHouseDatabaseProvider().OpenAsync(profile, "p", Token));
    }

    [Fact(Skip = DockerGate.SkipReason, SkipUnless = nameof(DockerGate.Enabled), SkipType = typeof(DockerGate))]
    public async Task Registry_OpensTheServer()
    {
        var registry = new ProviderRegistry();
        registry.Register(new ClickHouseDatabaseProvider());

        await using var connection = await registry.Get(DatabaseDialect.ClickHouse).OpenAsync(server.Profile(), ClickHouseFixture.Password, Token);
        await using var reader = await connection.ExecuteAsync("select 1", [], Token);
        var rows = await reader.ReadBatchAsync(10, Token);

        Assert.False(string.IsNullOrEmpty(connection.ServerVersion));
        Assert.Equal(1, Convert.ToInt32(rows![0][0], System.Globalization.CultureInfo.InvariantCulture));
    }
}
