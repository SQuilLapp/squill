using Squill.Core;
using Squill.Core.Security;
using Squill.Sql.Ddl;

namespace Squill.Sql.Security;

/// <summary>Builds the GRANT / REVOKE statements of a <see cref="PrivilegeChangeSet"/> for MySQL and SQL Server (PostgreSQL: <see cref="PostgresPrivilegeScript"/>).</summary>
public static class PrivilegeScripts
{
    /// <summary>Builds the script: grants first, then revokes, one statement per object merging its privileges.</summary>
    /// <param name="dialect">The engine: MySQL or SQL Server.</param>
    /// <param name="role">The user or role the changes apply to; MySQL: <c>name</c> (host <c>%</c>) or <c>name@host</c>.</param>
    /// <param name="changes">The pending changes.</param>
    /// <param name="connectionName">The connection name shown in the header comment.</param>
    /// <returns>The script; empty text when there are no changes.</returns>
    /// <exception cref="ArgumentException">The dialect is not MySQL or SQL Server, or a privilege does not exist on the engine (<c>TRUNCATE</c> on both, <c>TRIGGER</c> on SQL Server).</exception>
    public static PrivilegeScript Build(DatabaseDialect dialect, string role, PrivilegeChangeSet changes, string connectionName)
    {
        ArgumentNullException.ThrowIfNull(role);
        ArgumentNullException.ThrowIfNull(changes);
        if (dialect is not (DatabaseDialect.MySql or DatabaseDialect.SqlServer))
            throw new ArgumentException("Only MySQL and SQL Server are built here.", nameof(dialect));
        if (changes.Count == 0)
            return new PrivilegeScript(string.Empty, []);

        var account = dialect == DatabaseDialect.MySql ? MyAccount(role) : SqlQuoting.Quote(role, dialect);
        var statements = new List<string>();
        foreach (var kind in new[] { PrivilegeChangeKind.Grant, PrivilegeChangeKind.Revoke })
        {
            var groups = changes.Changes
                .Where(c => c.Change == kind)
                .GroupBy(c => (c.Schema, c.ObjectName))
                .OrderBy(g => g.Key.Schema, StringComparer.Ordinal)
                .ThenBy(g => g.Key.ObjectName, StringComparer.Ordinal);
            foreach (var g in groups)
            {
                var privileges = string.Join(", ", g.Select(c => c.Privilege).Distinct().Order().Select(p => Name(p, dialect)));
                var target = $"{SqlQuoting.Quote(g.Key.Schema, dialect)}.{SqlQuoting.Quote(g.Key.ObjectName, dialect)}";
                statements.Add(kind == PrivilegeChangeKind.Grant
                    ? $"GRANT {privileges} ON {target} TO {account};"
                    : $"REVOKE {privileges} ON {target} FROM {account};");
            }
        }

        return new PrivilegeScript($"-- Role {role} . {connectionName}{Environment.NewLine}{string.Join(Environment.NewLine, statements)}", statements);
    }

    private static string Name(PrivilegeKind kind, DatabaseDialect dialect) => kind switch
    {
        PrivilegeKind.Truncate => throw new ArgumentException("TRUNCATE is not a grantable privilege on this engine.", nameof(kind)),
        PrivilegeKind.Trigger when dialect == DatabaseDialect.SqlServer => throw new ArgumentException("TRIGGER is not a grantable privilege on SQL Server.", nameof(kind)),
        _ => kind.ToString().ToUpperInvariant(),
    };

    private static string MyAccount(string role) =>
        role.LastIndexOf('@') is > 0 and var at
            ? $"{SqlQuoting.Quote(role[..at], DatabaseDialect.MySql)}@{SqlQuoting.Quote(role[(at + 1)..], DatabaseDialect.MySql)}"
            : $"{SqlQuoting.Quote(role, DatabaseDialect.MySql)}@{SqlQuoting.Quote("%", DatabaseDialect.MySql)}";
}
