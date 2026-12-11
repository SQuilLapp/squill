using System.Globalization;
using Squill.Core;
using Squill.Core.Security;
using Squill.Sql.Ddl;
using Squill.Sql.Migration;

namespace Squill.Sql.Security;

/// <summary>Builds the statements that create, alter and drop users and roles and change their membership.</summary>
public static class RoleScript
{
    private const string Mask = "'********'";

    /// <summary>Gets whether <paramref name="dialect"/> has user and role statements (SQLite and the others do not; the script is then empty).</summary>
    /// <param name="dialect">The engine.</param>
    /// <returns><see langword="true"/> for PostgreSQL, MySQL and SQL Server.</returns>
    public static bool IsSupported(DatabaseDialect dialect) => dialect is DatabaseDialect.PostgreSql or DatabaseDialect.MySql or DatabaseDialect.SqlServer;

    /// <summary>Builds the preview script: every password is shown as <c>'********'</c>. This is the text to display and to store in the history.</summary>
    /// <param name="dialect">The engine.</param>
    /// <param name="changes">The changes, applied in order.</param>
    /// <returns>The script; empty when the engine is not supported or there is no change.</returns>
    public static MigrationScript Build(DatabaseDialect dialect, IReadOnlyList<RoleChange> changes) => Build(dialect, changes, mask: true);

    /// <summary>Builds the script to execute: passwords are real literals. Never display, log or store this text.</summary>
    /// <param name="dialect">The engine.</param>
    /// <param name="changes">The changes, applied in order.</param>
    /// <returns>The script; empty when the engine is not supported or there is no change.</returns>
    public static MigrationScript BuildExecutable(DatabaseDialect dialect, IReadOnlyList<RoleChange> changes) => Build(dialect, changes, mask: false);

    private static MigrationScript Build(DatabaseDialect d, IReadOnlyList<RoleChange> changes, bool mask)
    {
        ArgumentNullException.ThrowIfNull(changes);
        if (!IsSupported(d) || changes.Count == 0)
        {
            return new MigrationScript(string.Empty, 0, []);
        }

        var statements = new List<string>();
        foreach (var c in changes)
        {
            switch (d)
            {
                case DatabaseDialect.PostgreSql:
                    Postgres(c, mask, statements);
                    break;
                case DatabaseDialect.MySql:
                    MySql(c, mask, statements);
                    break;
                default:
                    SqlServer(c, mask, statements);
                    break;
            }
        }

        IReadOnlyList<MigrationNote> notes = d == DatabaseDialect.MySql ? [new MigrationNote(MigrationNoteKind.MySqlImplicitCommit, string.Empty)] : [];
        return new MigrationScript(string.Join(Environment.NewLine, statements), changes.Count, notes);
    }

    private static string Pw(string password, bool mask, bool backslashes = false) =>
        mask ? Mask : SqlQuoting.Literal(backslashes ? password.Replace("\\", "\\\\", StringComparison.Ordinal) : password);

    private static string Required(string? value, string what) => value ?? throw new ArgumentException($"{what} is required.");

    private static void Postgres(RoleChange c, bool mask, List<string> sql)
    {
        const DatabaseDialect D = DatabaseDialect.PostgreSql;
        var name = SqlQuoting.Quote(c.Name, D);
        switch (c.Kind)
        {
            case RoleChangeKind.Create:
            case RoleChangeKind.Alter:
                var options = new List<string>();
                if (c.CanLogin is { } login)
                    options.Add(login ? "LOGIN" : "NOLOGIN");
                if (c.Password is not null)
                    options.Add("PASSWORD " + Pw(c.Password, mask));
                if (c.Superuser is { } su)
                    options.Add(su ? "SUPERUSER" : "NOSUPERUSER");
                if (c.CreateDb is { } db)
                    options.Add(db ? "CREATEDB" : "NOCREATEDB");
                if (c.CreateRole is { } cr)
                    options.Add(cr ? "CREATEROLE" : "NOCREATEROLE");
                if (c.ValidUntil is { } until)
                    options.Add("VALID UNTIL " + SqlQuoting.Literal(until.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture)));
                if (c.ConnectionLimit is { } limit)
                    options.Add("CONNECTION LIMIT " + limit.ToString(CultureInfo.InvariantCulture));
                var verb = c.Kind == RoleChangeKind.Create ? "CREATE" : "ALTER";
                if (options.Count > 0)
                    sql.Add($"{verb} ROLE {name} WITH {string.Join(' ', options)};");
                else if (c.Kind == RoleChangeKind.Create)
                    sql.Add($"CREATE ROLE {name};");
                break;
            case RoleChangeKind.Drop:
                sql.Add($"DROP ROLE {name};");
                break;
            case RoleChangeKind.AddMember:
                sql.Add($"GRANT {name} TO {SqlQuoting.Quote(Required(c.Member, "Member"), D)};");
                break;
            default:
                sql.Add($"REVOKE {name} FROM {SqlQuoting.Quote(Required(c.Member, "Member"), D)};");
                break;
        }
    }

    // MySQL: an account is `name`@`host`; a role has no host unless one is given.
    private static string MyAccount(string name, string? host) =>
        SqlQuoting.Quote(name, DatabaseDialect.MySql) + (host is null ? string.Empty : "@" + SqlQuoting.Quote(host, DatabaseDialect.MySql));

    private static void MySql(RoleChange c, bool mask, List<string> sql)
    {
        switch (c.Kind)
        {
            case RoleChangeKind.Create when c.CanLogin == false:
                sql.Add($"CREATE ROLE {MyAccount(c.Name, c.Host)};");
                break;
            case RoleChangeKind.Create:
                var create = $"CREATE USER {MyAccount(c.Name, c.Host ?? "%")}";
                if (c.Password is not null)
                    create += " IDENTIFIED BY " + Pw(c.Password, mask, backslashes: true);
                if (c.ConnectionLimit is { } max)
                    create += " WITH MAX_USER_CONNECTIONS " + max.ToString(CultureInfo.InvariantCulture);
                sql.Add(create + ";");
                break;
            case RoleChangeKind.Alter:
                var alter = $"ALTER USER {MyAccount(c.Name, c.Host ?? "%")}";
                if (c.Password is not null)
                    alter += " IDENTIFIED BY " + Pw(c.Password, mask, backslashes: true);
                if (c.ConnectionLimit is { } limit)
                    alter += " WITH MAX_USER_CONNECTIONS " + limit.ToString(CultureInfo.InvariantCulture);
                if (c.Password is not null || c.ConnectionLimit is not null)
                    sql.Add(alter + ";");
                break;
            case RoleChangeKind.Drop:
                sql.Add($"DROP USER {MyAccount(c.Name, c.Host ?? (c.CanLogin == false ? null : "%"))};");
                break;
            case RoleChangeKind.AddMember:
                sql.Add($"GRANT {MyAccount(c.Name, c.Host)} TO {MyAccount(Required(c.Member, "Member"), c.MemberHost ?? "%")};");
                break;
            default:
                sql.Add($"REVOKE {MyAccount(c.Name, c.Host)} FROM {MyAccount(Required(c.Member, "Member"), c.MemberHost ?? "%")};");
                break;
        }
    }

    private static void SqlServer(RoleChange c, bool mask, List<string> sql)
    {
        const DatabaseDialect D = DatabaseDialect.SqlServer;
        var name = SqlQuoting.Quote(c.Name, D);
        switch (c.Kind)
        {
            case RoleChangeKind.Create when c.CanLogin == false:
                sql.Add($"CREATE ROLE {name};");
                break;
            case RoleChangeKind.Create:
                sql.Add(c.Password is null ? $"CREATE LOGIN {name} WITHOUT CREDENTIAL;" : $"CREATE LOGIN {name} WITH PASSWORD = {Pw(c.Password, mask)};");
                sql.Add($"CREATE USER {name} FOR LOGIN {name};");
                if (c.Superuser == true)
                    sql.Add($"ALTER SERVER ROLE [sysadmin] ADD MEMBER {name};");
                break;
            case RoleChangeKind.Alter:
                if (c.Password is not null)
                    sql.Add($"ALTER LOGIN {name} WITH PASSWORD = {Pw(c.Password, mask)};");
                if (c.CanLogin is { } enabled)
                    sql.Add($"ALTER LOGIN {name} {(enabled ? "ENABLE" : "DISABLE")};");
                if (c.Superuser is { } sysadmin)
                    sql.Add($"ALTER SERVER ROLE [sysadmin] {(sysadmin ? "ADD" : "DROP")} MEMBER {name};");
                break;
            case RoleChangeKind.Drop when c.CanLogin == true:
                sql.Add($"DROP USER {name};");
                sql.Add($"DROP LOGIN {name};");
                break;
            case RoleChangeKind.Drop:
                sql.Add($"DROP ROLE {name};");
                break;
            case RoleChangeKind.AddMember:
                sql.Add($"ALTER ROLE {name} ADD MEMBER {SqlQuoting.Quote(Required(c.Member, "Member"), D)};");
                break;
            default:
                sql.Add($"ALTER ROLE {name} DROP MEMBER {SqlQuoting.Quote(Required(c.Member, "Member"), D)};");
                break;
        }
    }
}
