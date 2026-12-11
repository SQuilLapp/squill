using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Squill.Core;
using Xunit;

namespace Squill.Data.ClickHouse.Tests;

/// <summary>Gate for tests that need Docker: they run only when <c>SQUILL_DOCKER_TESTS=1</c>.</summary>
public static class DockerGate
{
    public const string SkipReason = "Set SQUILL_DOCKER_TESTS=1 to run the Docker tests.";

    public static bool Enabled => Environment.GetEnvironmentVariable("SQUILL_DOCKER_TESTS") == "1";
}

/// <summary>Starts a ClickHouse server container (image pinned to the version measured in P21-13).</summary>
public sealed class ClickHouseFixture : IAsyncLifetime
{
    public const string UserName = "squill";
    public const string Password = "squill-test";

    private IContainer? _container;

    // The profile needs a dialect and ClickHouse has none until P22-17; the connection ignores it.
    public ConnectionProfile Profile() =>
        new(Guid.NewGuid(), "clickhouse", DatabaseDialect.MySql, "127.0.0.1", _container!.GetMappedPublicPort(8123), null, UserName, null, null);

    public Task<ClickHouseDatabaseConnection> OpenAsync(string? password = Password) =>
        ClickHouseDatabaseConnection.OpenAsync(Profile(), password, TestContext.Current.CancellationToken).AsTask();

    public async ValueTask InitializeAsync()
    {
        if (!DockerGate.Enabled)
            return;
        _container = new ContainerBuilder("docker.io/clickhouse/clickhouse-server:26.11")
            .WithEnvironment("CLICKHOUSE_USER", UserName)
            .WithEnvironment("CLICKHOUSE_PASSWORD", Password)
            .WithPortBinding(8123, true)
            .Build();
        await _container.StartAsync();

        // The port answers before the server is ready: retry a real connect.
        var deadline = DateTime.UtcNow.AddMinutes(2);
        while (true)
        {
            try
            {
                await using var connection = await OpenAsync();
                return;
            }
            catch (Exception) when (DateTime.UtcNow < deadline)
            {
                await Task.Delay(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken);
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_container is not null)
            await _container.DisposeAsync();
    }
}
