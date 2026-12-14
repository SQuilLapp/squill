using Microsoft.Data.SqlClient;
using Squill.Core.Security;

namespace Squill.Data.SqlServer;

/// <summary>Reads database users, roles, memberships and table permissions of the current database from the <c>sys.database_*</c> views, one session per call.</summary>
internal static class SqlServerSecurityReader
{
    // A user can log in when it has an authentication method (not WITHOUT LOGIN) and its server login, when that login is visible, is enabled.
    private const string PrincipalsSql = """
        select dp.principal_id, dp.name,
               cast(case when dp.type = 'R' or dp.authentication_type = 0 or coalesce(sp.is_disabled, 0) = 1 then 0 else 1 end as bit),
               cast(case when sp.name is not null and is_srvrolemember('sysadmin', sp.name) = 1 then 1 else 0 end as bit),
               dp.is_fixed_role
        from sys.database_principals dp
        left join sys.server_principals sp on sp.sid = dp.sid and dp.type in ('S', 'U', 'G')
        where dp.type in ('S', 'U', 'G', 'E', 'X', 'R')
          and (dp.is_fixed_role = 1 or dp.name not in ('dbo', 'guest', 'INFORMATION_SCHEMA', 'sys', 'public'))
        order by dp.name
        """;

    private const string MembersSql = "select role_principal_id, member_principal_id from sys.database_role_members";

    private const string SchemasSql = """
        select name from sys.schemas
        where name not in ('sys', 'INFORMATION_SCHEMA', 'guest') and name not like 'db[_]%'
        order by name
        """;

    // Table level (class 1, whole object) and schema level (class 3) grants; WITH GRANT OPTION (W) counts as granted.
    private const string PermissionsSql = """
        select grantee_principal_id, class, major_id, permission_name from sys.database_permissions
        where state in ('G', 'W') and class in (1, 3) and minor_id = 0
          and permission_name in ('SELECT', 'INSERT', 'UPDATE', 'DELETE', 'REFERENCES')
        """;

    /// <summary>Reads the users and roles of the current database.</summary>
    /// <param name="connectionString">Connection string of the reading session, separate from the user's.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The principals ordered by name; <c>dbo</c>, <c>guest</c> and <c>public</c> are left out, fixed roles are kept only where they carry members.</returns>
    /// <exception cref="SecurityUnavailableException">The permission to read the catalog is denied.</exception>
    public static async ValueTask<IReadOnlyList<RoleInfo>> ReadRolesAsync(string connectionString, CancellationToken cancellationToken)
    {
        try
        {
            await using var connection = await OpenAsync(connectionString, cancellationToken);
            var principals = await QueryAsync(connection, PrincipalsSql, [], r => (Id: r.GetInt32(0), Name: r.GetString(1), Login: r.GetBoolean(2), Super: r.GetBoolean(3), Fixed: r.GetBoolean(4)), cancellationToken);
            var names = principals.ToDictionary(p => p.Id, p => p.Name);
            var members = (await QueryAsync(connection, MembersSql, [], r => (Role: r.GetInt32(0), Member: r.GetInt32(1)), cancellationToken))
                .Where(m => names.ContainsKey(m.Role) && names.ContainsKey(m.Member)).ToList();
            var used = members.SelectMany(m => new[] { m.Role, m.Member }).ToHashSet();
            return
            [
                .. principals.Where(p => !p.Fixed || used.Contains(p.Id)).Select(p => new RoleInfo(
                    p.Name,
                    p.Login,
                    p.Super,
                    true,
                    [.. members.Where(m => m.Member == p.Id).Select(m => names[m.Role]).Order(StringComparer.Ordinal)],
                    [.. members.Where(m => m.Role == p.Id).Select(m => names[m.Member]).Order(StringComparer.Ordinal)])),
            ];
        }
        catch (SqlException ex) when (IsDenied(ex))
        {
            throw new SecurityUnavailableException("security.permission", ex.Message);
        }
    }

    /// <summary>Lists the user schemas of the current database.</summary>
    /// <param name="connectionString">Connection string of the reading session.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The schema names ordered by name.</returns>
    public static async ValueTask<IReadOnlyList<string>> ListSchemasAsync(string connectionString, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(connectionString, cancellationToken);
        return await QueryAsync(connection, SchemasSql, [], r => r.GetString(0), cancellationToken);
    }

    /// <summary>Reads the table permissions of one principal: direct, through its roles and through <c>public</c>.</summary>
    /// <param name="connectionString">Connection string of the reading session.</param>
    /// <param name="role">The user or role name.</param>
    /// <param name="schemas">The schemas to read.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>One entry per table and view, ordered by schema then name.</returns>
    /// <exception cref="SecurityUnavailableException">The permission to read the catalog is denied.</exception>
    /// <remarks>
    /// Grants, schema-level grants and the fixed roles <c>db_owner</c>, <c>db_datareader</c> and <c>db_datawriter</c> are counted.
    /// shortcut: <c>DENY</c> and database-wide grants are ignored, upgrade when the matrix must show effective permissions.
    /// </remarks>
    public static async ValueTask<IReadOnlyList<ObjectPrivileges>> ReadPrivilegesAsync(
        string connectionString, string role, IReadOnlyList<string> schemas, CancellationToken cancellationToken)
    {
        if (schemas.Count == 0)
            return [];
        var inList = string.Join(", ", schemas.Select((_, i) => "@s" + i));
        SqlParameter[] Parameters() => [.. schemas.Select((s, i) => new SqlParameter("@s" + i, s))];
        try
        {
            await using var connection = await OpenAsync(connectionString, cancellationToken);
            var principals = await QueryAsync(connection, "select principal_id, name from sys.database_principals", [], r => (Id: r.GetInt32(0), Name: r.GetString(1)), cancellationToken);
            var names = principals.ToDictionary(p => p.Id, p => p.Name);
            var edges = await QueryAsync(connection, MembersSql, [], r => (Role: r.GetInt32(0), Member: r.GetInt32(1)), cancellationToken);

            // The subject (empty source), the roles it holds transitively, and public (everybody holds it).
            var sources = new Dictionary<int, string>();
            if (principals.FirstOrDefault(p => string.Equals(p.Name, role, StringComparison.OrdinalIgnoreCase)) is { Name: not null } subject)
            {
                sources[subject.Id] = string.Empty;
                var queue = new Queue<int>([subject.Id]);
                while (queue.Count > 0)
                {
                    var current = queue.Dequeue();
                    foreach (var edge in edges.Where(e => e.Member == current).OrderBy(e => names[e.Role], StringComparer.Ordinal))
                        if (sources.TryAdd(edge.Role, names[edge.Role]))
                            queue.Enqueue(edge.Role);
                }
            }

            // public has principal_id 0.
            if (principals.FirstOrDefault(p => p.Name == "public") is { Name: not null } everybody)
                sources.TryAdd(everybody.Id, "public");

            var objects = await QueryAsync(
                connection,
                $"select s.schema_id, s.name, o.object_id, o.name, o.type from sys.objects o join sys.schemas s on s.schema_id = o.schema_id where o.type in ('U', 'V') and o.is_ms_shipped = 0 and s.name in ({inList})",
                Parameters(),
                r => (SchemaId: r.GetInt32(0), Schema: r.GetString(1), ObjectId: r.GetInt32(2), Name: r.GetString(3), View: r.GetString(4).Trim() == "V"),
                cancellationToken);
            var permissions = (await QueryAsync(connection, PermissionsSql, [], r => (Grantee: r.GetInt32(0), Class: r.GetByte(1), Major: r.GetInt32(2), Type: r.GetString(3)), cancellationToken))
                .Where(p => sources.ContainsKey(p.Grantee))
                .ToLookup(p => (p.Class, p.Major));

            return
            [
                .. objects.OrderBy(o => o.Schema, StringComparer.Ordinal).ThenBy(o => o.Name, StringComparer.Ordinal).Select(o =>
                {
                    var states = new Dictionary<PrivilegeKind, PrivilegeState>();
                    void Add(PrivilegeKind kind, string source)
                    {
                        // Direct (empty source) wins; otherwise the first holder found.
                        if (!states.TryGetValue(kind, out var existing) || (source.Length == 0 && existing.Kind != PrivilegeStateKind.Granted))
                            states[kind] = source.Length == 0 ? PrivilegeState.Granted : PrivilegeState.Inherited(source);
                    }

                    foreach (var p in permissions[(1, o.ObjectId)].Concat(permissions[(3, o.SchemaId)]))
                        if (Parse(p.Type) is { } kind)
                            Add(kind, sources[p.Grantee]);
                    foreach (var (id, source) in sources)
                        foreach (var kind in FixedRoleKinds(names[id]))
                            Add(kind, source);
                    return new ObjectPrivileges(o.Schema, o.Name, o.View ? ObjectKind.View : ObjectKind.Table, states);
                }),
            ];
        }
        catch (SqlException ex) when (IsDenied(ex))
        {
            throw new SecurityUnavailableException("security.permission", ex.Message);
        }
    }

    private static PrivilegeKind[] FixedRoleKinds(string role) => role switch
    {
        "db_owner" => [PrivilegeKind.Select, PrivilegeKind.Insert, PrivilegeKind.Update, PrivilegeKind.Delete, PrivilegeKind.References],
        "db_datareader" => [PrivilegeKind.Select],
        "db_datawriter" => [PrivilegeKind.Insert, PrivilegeKind.Update, PrivilegeKind.Delete],
        _ => [],
    };

    private static PrivilegeKind? Parse(string type) => type switch
    {
        "SELECT" => PrivilegeKind.Select,
        "INSERT" => PrivilegeKind.Insert,
        "UPDATE" => PrivilegeKind.Update,
        "DELETE" => PrivilegeKind.Delete,
        "REFERENCES" => PrivilegeKind.References,
        _ => null,
    };

    // 229 / 230 permission denied on an object / column, 262 on a statement, 297 / 300 on a view or server state.
    private static bool IsDenied(SqlException ex) => ex.Number is 229 or 230 or 262 or 297 or 300;

    private static async ValueTask<SqlConnection> OpenAsync(string connectionString, CancellationToken cancellationToken)
    {
        var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        return connection;
    }

    private static async ValueTask<List<T>> QueryAsync<T>(SqlConnection connection, string sql, SqlParameter[] parameters, Func<SqlDataReader, T> map, CancellationToken cancellationToken)
    {
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddRange(parameters);
        var result = new List<T>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
            result.Add(map(reader));
        return result;
    }
}
