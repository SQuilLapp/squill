using MySqlConnector;
using Squill.Core;
using Squill.Core.Activity;
using Squill.Core.Plans;
using Squill.Core.Security;
using Squill.Core.Transactions;

namespace Squill.Data.MySql;

/// <summary>MySQL implementation of <see cref="IDatabaseConnection"/> over one open connection.</summary>
internal sealed class MySqlDatabaseConnection(MySqlConnection connection, int commandTimeoutSeconds, string connectionString) : IDatabaseConnection, IPlanReader, ITransactionProbe, IActivityReader, ISecurityReader
{
    /// <inheritdoc />
    public string ServerVersion => connection.ServerVersion;

    /// <inheritdoc />
    public async ValueTask<IResultReader> ExecuteAsync(string sql, IReadOnlyList<QueryParameter> parameters, CancellationToken cancellationToken)
    {
        var command = new MySqlCommand(sql, connection) { CommandTimeout = commandTimeoutSeconds };
        var messages = new List<string>();
        MySqlInfoMessageEventHandler handler = (_, a) => { foreach (var e in a.Errors) messages.Add(e.Message); };
        connection.InfoMessage += handler;
        try
        {
            foreach (var parameter in parameters)
                command.Parameters.Add(new MySqlParameter(parameter.Name, parameter.Value ?? DBNull.Value));
            var reader = await command.ExecuteReaderAsync(cancellationToken);
            return new MySqlResultReader(command, reader, messages, () => connection.InfoMessage -= handler);
        }
        catch
        {
            connection.InfoMessage -= handler;
            await command.DisposeAsync();
            throw;
        }
    }

    /// <inheritdoc />
    public bool SupportsActualPlan => true;

    /// <inheritdoc />
    public ValueTask<QueryPlan> ExplainAsync(string sql, IReadOnlyList<QueryParameter> parameters, PlanMode mode, CancellationToken cancellationToken) =>
        MySqlPlanReader.ExplainAsync(connection, commandTimeoutSeconds, sql, parameters, mode, cancellationToken);

    /// <inheritdoc />
    public bool SupportsCancelQuery => true;

    /// <inheritdoc />
    public ValueTask<ActivitySnapshot> ReadAsync(CancellationToken cancellationToken) =>
        MySqlActivityReader.ReadAsync(connectionString, cancellationToken);

    /// <inheritdoc />
    public ValueTask CancelQueryAsync(string sessionId, CancellationToken cancellationToken) =>
        MySqlActivityReader.CancelAsync(connectionString, sessionId, cancellationToken);

    /// <inheritdoc />
    public ValueTask TerminateSessionAsync(string sessionId, CancellationToken cancellationToken) =>
        MySqlActivityReader.TerminateAsync(connectionString, sessionId, cancellationToken);

    /// <inheritdoc />
    /// <exception cref="SecurityUnavailableException">The server is MariaDB (no <c>mysql.role_edges</c>), or the login may not read <c>mysql.user</c>.</exception>
    public ValueTask<IReadOnlyList<RoleInfo>> ReadRolesAsync(CancellationToken cancellationToken)
    {
        EnsureMySql();
        return MySqlSecurityReader.ReadRolesAsync(connectionString, cancellationToken);
    }

    /// <inheritdoc />
    /// <exception cref="SecurityUnavailableException">The server is MariaDB, or the login may not read <c>mysql.role_edges</c>.</exception>
    public ValueTask<IReadOnlyList<ObjectPrivileges>> ReadPrivilegesAsync(string role, IReadOnlyList<string> schemas, CancellationToken cancellationToken)
    {
        EnsureMySql();
        return MySqlSecurityReader.ReadPrivilegesAsync(connectionString, role, schemas, cancellationToken);
    }

    /// <inheritdoc />
    public ValueTask<IReadOnlyList<string>> ListSchemasAsync(CancellationToken cancellationToken) =>
        MySqlSecurityReader.ListSchemasAsync(connectionString, cancellationToken);

    private void EnsureMySql()
    {
        if (MySqlPlanReader.IsMariaDb(connection))
            throw new SecurityUnavailableException("security.unsupported", "The security readers support MySQL, not MariaDB.");
    }

    /// <inheritdoc />
    public ValueTask<SchemaSnapshot> ReadSchemaAsync(CancellationToken cancellationToken) =>
        MySqlSchemaReader.ReadAsync(connection, cancellationToken);

    /// <inheritdoc />
    public async ValueTask<IReadOnlyList<string>> ListDatabasesAsync(CancellationToken cancellationToken)
    {
        await using var reader = await ExecuteAsync("select schema_name from information_schema.schemata where schema_name not in ('information_schema','mysql','performance_schema','sys') order by 1", [], cancellationToken);
        return [.. (await reader.ReadAllAsync(256, cancellationToken)).Select(r => (string)r[0]!)];
    }

    /// <inheritdoc />
    /// <remarks>
    /// MariaDB answers from <c>@@in_transaction</c>. MySQL 8.4 has no "am I in a transaction" variable, <c>performance_schema.events_transactions_current</c>
    /// needs a SELECT grant that ordinary users lack and <c>information_schema.innodb_trx</c> needs PROCESS and misses read-only transactions (proven in the tests), so MySQL is always unknown.
    /// </remarks>
    public async ValueTask<TransactionProbeResult> ProbeAsync(CancellationToken cancellationToken)
    {
        if (!MySqlPlanReader.IsMariaDb(connection))
            return TransactionProbeResult.Unknown;
        await using var command = new MySqlCommand("SELECT @@in_transaction", connection) { CommandTimeout = commandTimeoutSeconds };
        return new TransactionProbeResult(Convert.ToInt64(await command.ExecuteScalarAsync(cancellationToken), System.Globalization.CultureInfo.InvariantCulture) != 0, false);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        // MySqlConnector pools the connection: an open transaction (and its locks) would otherwise survive until the next user of the pool resets it.
        try
        {
            await using var rollback = new MySqlCommand("ROLLBACK", connection) { CommandTimeout = commandTimeoutSeconds };
            await rollback.ExecuteNonQueryAsync();
        }
        catch (Exception ex) when (ex is MySqlException or InvalidOperationException)
        {
            // Closing the connection below is what matters.
        }

        await connection.DisposeAsync();
    }
}
