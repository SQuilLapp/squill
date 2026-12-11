using Squill.Core;

namespace Squill.Data.ClickHouse;

/// <summary>Opens ClickHouse connections over the HTTP interface.</summary>
public sealed class ClickHouseDatabaseProvider : IDatabaseProvider
{
    /// <summary>The HTTP port of a ClickHouse server.</summary>
    public const int DefaultPort = 8123;

    /// <inheritdoc />
    public DatabaseDialect Dialect => DatabaseDialect.ClickHouse;

    /// <inheritdoc />
    public ValueTask<IDatabaseConnection> OpenAsync(ConnectionProfile profile, string? password, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (string.IsNullOrEmpty(profile.Host))
            throw new ArgumentException("A ClickHouse profile requires a host.", nameof(profile));
        return OpenCoreAsync(profile, password, cancellationToken);
    }

    private static async ValueTask<IDatabaseConnection> OpenCoreAsync(ConnectionProfile profile, string? password, CancellationToken cancellationToken) =>
        await ClickHouseDatabaseConnection.OpenAsync(profile, password, cancellationToken);
}
