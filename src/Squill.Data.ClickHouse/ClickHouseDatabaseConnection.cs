using ClickHouse.Client.ADO;
using ClickHouse.Client.ADO.Parameters;
using Squill.Core;

namespace Squill.Data.ClickHouse;

/// <summary>ClickHouse implementation of <see cref="IDatabaseConnection"/> over the HTTP interface (read-mostly: no transactions, no grid editing).</summary>
public sealed class ClickHouseDatabaseConnection : IDatabaseConnection
{
    private readonly ClickHouseConnection _connection;
    private readonly int _commandTimeoutSeconds;

    private ClickHouseDatabaseConnection(ClickHouseConnection connection, int commandTimeoutSeconds)
    {
        _connection = connection;
        _commandTimeoutSeconds = commandTimeoutSeconds;
    }

    /// <summary>Builds the <c>ClickHouse.Client</c> connection string for a profile.</summary>
    /// <param name="profile">Profile with host, optional port (default 8123), database (default <c>default</c>) and user.</param>
    /// <param name="password">Password, or <c>null</c> for none.</param>
    /// <returns>The connection string; <c>Protocol=https</c> when TLS is <see cref="TlsMode.Require"/> or <see cref="TlsMode.VerifyFull"/>.</returns>
    /// <exception cref="ArgumentException">The profile has no host.</exception>
    public static string BuildConnectionString(ConnectionProfile profile, string? password)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (string.IsNullOrEmpty(profile.Host))
            throw new ArgumentException("A ClickHouse profile requires a host.", nameof(profile));
        var https = profile.Tls is TlsMode.Require or TlsMode.VerifyFull;
        var builder = new ClickHouseConnectionStringBuilder
        {
            Host = profile.Host,
            Port = (ushort)(profile.Port ?? 8123),
            Database = string.IsNullOrEmpty(profile.Database) ? "default" : profile.Database,
            Username = string.IsNullOrEmpty(profile.UserName) ? "default" : profile.UserName,
            Password = password ?? string.Empty,
            Protocol = https ? "https" : "http",
        };
        // shortcut: TLS is not verified against a server, TlsCaFile, client certificates and TlsServerName are ignored; wire them with the TLS proof.
        return builder.ConnectionString;
    }

    /// <summary>Opens a connection and reads the server version.</summary>
    /// <param name="profile">Profile of the server.</param>
    /// <param name="password">Password, or <c>null</c> for none.</param>
    /// <param name="cancellationToken">Cancels the connect.</param>
    /// <returns>The open connection.</returns>
    public static async ValueTask<ClickHouseDatabaseConnection> OpenAsync(ConnectionProfile profile, string? password, CancellationToken cancellationToken)
    {
        var connection = new ClickHouseConnection(BuildConnectionString(profile, password));
        try
        {
            await connection.OpenAsync(cancellationToken);
            return new ClickHouseDatabaseConnection(connection, profile.CommandTimeoutSeconds);
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    /// <inheritdoc />
    public string ServerVersion => _connection.ServerVersion;

    /// <inheritdoc />
    public async ValueTask<IResultReader> ExecuteAsync(string sql, IReadOnlyList<QueryParameter> parameters, CancellationToken cancellationToken)
    {
        var command = _connection.CreateCommand();
        try
        {
            command.CommandText = ClickHouseParameters.Rewrite(ClickHouseStatements.StripFormat(sql), parameters);
            if (_commandTimeoutSeconds > 0)
                command.CommandTimeout = _commandTimeoutSeconds;
            // The summary header (written_rows) is sent with the response headers, before a write has run, unless the server waits for the end of the query; never for selects, which must stream.
            if (ClickHouseStatements.IsWrite(sql))
                command.CustomSettings["wait_end_of_query"] = 1;
            foreach (var p in parameters)
                command.Parameters.Add(new ClickHouseDbParameter
                {
                    ParameterName = p.Name.TrimStart('@'),
                    Value = ClickHouseParameters.Bindable(p.Value),
                    ClickHouseType = ClickHouseParameters.TypeOf(p.Value),
                });
            var reader = await command.ExecuteReaderAsync(cancellationToken);
            return new ClickHouseResultReader(command, reader);
        }
        catch
        {
            await command.DisposeAsync();
            throw;
        }
    }

    /// <inheritdoc />
    public ValueTask<SchemaSnapshot> ReadSchemaAsync(CancellationToken cancellationToken) =>
        ClickHouseSchemaReader.ReadAsync(this, cancellationToken);

    /// <inheritdoc />
    public async ValueTask<IReadOnlyList<string>> ListDatabasesAsync(CancellationToken cancellationToken)
    {
        await using var reader = await ExecuteAsync("SELECT name FROM system.databases WHERE name NOT IN ('system','INFORMATION_SCHEMA','information_schema') ORDER BY name", [], cancellationToken);
        return [.. (await reader.ReadAllAsync(256, cancellationToken)).Select(r => (string)r[0]!)];
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync() => _connection.DisposeAsync();
}
