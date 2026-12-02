using MySqlConnector;
using Squill.Core.Security;

namespace Squill.Data.MySql;

/// <summary>Reads accounts, roles, role grants and table privileges from <c>mysql.*</c> and <c>information_schema</c>, one session per call.</summary>
internal static class MySqlSecurityReader
{
    private const string AccountsSql = """
        select User, Host, account_locked = 'N', Super_priv = 'Y' from mysql.user
        where User <> '' and User not in ('mysql.sys', 'mysql.session', 'mysql.infoschema')
        order by User, Host
        """;

    private const string EdgesSql = "select FROM_USER, FROM_HOST, TO_USER, TO_HOST from mysql.role_edges";

    private const string SchemasSql = """
        select schema_name from information_schema.schemata
        where schema_name not in ('information_schema', 'mysql', 'performance_schema', 'sys')
        order by 1
        """;

    /// <summary>Reads the accounts and roles.</summary>
    /// <param name="connectionString">Connection string of the reading session, separate from the user's.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The roles ordered by name then host.</returns>
    /// <exception cref="SecurityUnavailableException">The login may not read <c>mysql.user</c>.</exception>
    public static async ValueTask<IReadOnlyList<RoleInfo>> ReadRolesAsync(string connectionString, CancellationToken cancellationToken)
    {
        try
        {
            await using var connection = await OpenAsync(connectionString, cancellationToken);
            var accounts = await QueryAsync(connection, AccountsSql, [], r => (User: r.GetString(0), Host: r.GetString(1), Login: Convert.ToInt64(r.GetValue(2), System.Globalization.CultureInfo.InvariantCulture) != 0, Super: Convert.ToInt64(r.GetValue(3), System.Globalization.CultureInfo.InvariantCulture) != 0), cancellationToken);
            var edges = await ReadEdgesAsync(connection, cancellationToken);
            return
            [
                .. accounts.Select(a => new RoleInfo(
                    a.User,
                    a.Login,
                    a.Super,
                    true,
                    [.. edges.Where(e => e.Member == (a.User, a.Host)).Select(e => Label(e.Role)).Order(StringComparer.Ordinal)],
                    [.. edges.Where(e => e.Role == (a.User, a.Host)).Select(e => Label(e.Member)).Order(StringComparer.Ordinal)]) { Host = a.Host }),
            ];
        }
        catch (MySqlException ex) when (IsDenied(ex))
        {
            throw new SecurityUnavailableException("security.permission", ex.Message);
        }
    }

    /// <summary>Lists the user schemas.</summary>
    /// <param name="connectionString">Connection string of the reading session.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The schema names ordered by name.</returns>
    public static async ValueTask<IReadOnlyList<string>> ListSchemasAsync(string connectionString, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(connectionString, cancellationToken);
        return await QueryAsync(connection, SchemasSql, [], r => r.GetString(0), cancellationToken);
    }

    /// <summary>Reads the table privileges of one account, direct and through the roles granted to it.</summary>
    /// <param name="connectionString">Connection string of the reading session.</param>
    /// <param name="role">The account: <c>name</c> (host <c>%</c>) or <c>name@host</c>.</param>
    /// <param name="schemas">The schemas to read.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>One entry per table and view, ordered by schema then name. Global (<c>*.*</c>) privileges are not table cells and are not returned.</returns>
    /// <exception cref="SecurityUnavailableException">The login may not read <c>mysql.role_edges</c>.</exception>
    public static async ValueTask<IReadOnlyList<ObjectPrivileges>> ReadPrivilegesAsync(
        string connectionString, string role, IReadOnlyList<string> schemas, CancellationToken cancellationToken)
    {
        if (schemas.Count == 0)
            return [];
        var inList = string.Join(", ", schemas.Select((_, i) => "@s" + i));
        MySqlParameter[] Parameters() => [.. schemas.Select((s, i) => new MySqlParameter("@s" + i, s))];
        try
        {
            await using var connection = await OpenAsync(connectionString, cancellationToken);
            var subject = Parse(role);
            var edges = await ReadEdgesAsync(connection, cancellationToken);

            // The subject (empty source) and every role it holds, transitively; the label of a role names the source of an inherited privilege.
            var sources = new Dictionary<string, string>(StringComparer.Ordinal) { [Grantee(subject)] = string.Empty };
            var queue = new Queue<(string, string)>();
            queue.Enqueue(subject);
            while (queue.Count > 0)
            {
                var current = queue.Dequeue();
                foreach (var edge in edges.Where(e => e.Member == current).OrderBy(e => e.Role.User, StringComparer.Ordinal))
                    if (sources.TryAdd(Grantee(edge.Role), Label(edge.Role)))
                        queue.Enqueue(edge.Role);
            }

            var objects = await QueryAsync(
                connection,
                $"select TABLE_SCHEMA, TABLE_NAME, TABLE_TYPE from information_schema.TABLES where TABLE_SCHEMA in ({inList}) and TABLE_TYPE in ('BASE TABLE', 'VIEW')",
                Parameters(),
                r => (Schema: r.GetString(0), Name: r.GetString(1), View: r.GetString(2) == "VIEW"),
                cancellationToken);
            var tableGrants = await QueryAsync(
                connection,
                $"select GRANTEE, TABLE_SCHEMA, TABLE_NAME, PRIVILEGE_TYPE from information_schema.TABLE_PRIVILEGES where TABLE_SCHEMA in ({inList})",
                Parameters(),
                r => (Grantee: r.GetString(0), Schema: r.GetString(1), Name: (string?)r.GetString(2), Type: r.GetString(3)),
                cancellationToken);
            var schemaGrants = await QueryAsync(
                connection,
                $"select GRANTEE, TABLE_SCHEMA, PRIVILEGE_TYPE from information_schema.SCHEMA_PRIVILEGES where TABLE_SCHEMA in ({inList})",
                Parameters(),
                r => (Grantee: r.GetString(0), Schema: r.GetString(1), Name: (string?)null, Type: r.GetString(2)),
                cancellationToken);

            var grants = tableGrants.Concat(schemaGrants)
                .Where(g => sources.ContainsKey(g.Grantee) && ParsePrivilege(g.Type) is not null)
                .ToLookup(g => (g.Schema, g.Name));
            return
            [
                .. objects.OrderBy(o => o.Schema, StringComparer.Ordinal).ThenBy(o => o.Name, StringComparer.Ordinal).Select(o =>
                {
                    var states = new Dictionary<PrivilegeKind, PrivilegeState>();
                    // A direct grant wins over an inherited one; among inherited ones the first found.
                    foreach (var g in grants[(o.Schema, (string?)o.Name)].Concat(grants[(o.Schema, null)]).OrderBy(g => sources[g.Grantee].Length == 0 ? 0 : 1))
                    {
                        var kind = ParsePrivilege(g.Type)!.Value;
                        if (!states.ContainsKey(kind))
                            states[kind] = sources[g.Grantee].Length == 0 ? PrivilegeState.Granted : PrivilegeState.Inherited(sources[g.Grantee]);
                    }

                    return new ObjectPrivileges(o.Schema, o.Name, o.View ? ObjectKind.View : ObjectKind.Table, states);
                }),
            ];
        }
        catch (MySqlException ex) when (IsDenied(ex))
        {
            throw new SecurityUnavailableException("security.permission", ex.Message);
        }
    }

    private static async ValueTask<List<((string User, string Host) Role, (string User, string Host) Member)>> ReadEdgesAsync(MySqlConnection connection, CancellationToken cancellationToken) =>
        await QueryAsync(connection, EdgesSql, [], r => ((r.GetString(0), r.GetString(1)), (r.GetString(2), r.GetString(3))), cancellationToken);

    private static string Label((string User, string Host) account) => account.Host == "%" ? account.User : $"{account.User}@{account.Host}";

    // information_schema writes a grantee as 'user'@'host' with quotes doubled.
    private static string Grantee((string User, string Host) account) => $"'{account.User.Replace("'", "''", StringComparison.Ordinal)}'@'{account.Host.Replace("'", "''", StringComparison.Ordinal)}'";

    private static (string User, string Host) Parse(string role) =>
        role.LastIndexOf('@') is > 0 and var at ? (role[..at], role[(at + 1)..]) : (role, "%");

    // Denied reads: 1044 database access, 1142 table access, 1143 column access.
    private static bool IsDenied(MySqlException ex) => ex.Number is 1044 or 1142 or 1143;

    private static PrivilegeKind? ParsePrivilege(string type) => type switch
    {
        "SELECT" => PrivilegeKind.Select,
        "INSERT" => PrivilegeKind.Insert,
        "UPDATE" => PrivilegeKind.Update,
        "DELETE" => PrivilegeKind.Delete,
        "REFERENCES" => PrivilegeKind.References,
        "TRIGGER" => PrivilegeKind.Trigger,
        _ => null,
    };

    private static async ValueTask<MySqlConnection> OpenAsync(string connectionString, CancellationToken cancellationToken)
    {
        var connection = new MySqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        return connection;
    }

    private static async ValueTask<List<T>> QueryAsync<T>(MySqlConnection connection, string sql, MySqlParameter[] parameters, Func<MySqlDataReader, T> map, CancellationToken cancellationToken)
    {
        await using var command = new MySqlCommand(sql, connection);
        command.Parameters.AddRange(parameters);
        var result = new List<T>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
            result.Add(map(reader));
        return result;
    }
}
