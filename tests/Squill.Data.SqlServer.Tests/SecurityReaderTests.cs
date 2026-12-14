using Squill.Core;
using Squill.Core.Security;
using Squill.Sql.Security;
using Xunit;

namespace Squill.Data.SqlServer.Tests;

public sealed class SecurityReaderTests(SqlServerFixture server) : IClassFixture<SqlServerFixture>
{
    private static readonly string[] ServerSetup =
    [
        "create database sec_db",
        "create login analyst with password = 'Squill-Test-1234', check_policy = off",
        "create login reader with password = 'Squill-Test-1234', check_policy = off",
    ];

    private static readonly string[] DatabaseSetup =
    [
        "create schema sec_a",
        "create table sec_a.t1(id int)",
        "create table sec_a.t2(id int)",
        "create view sec_a.v1 as select id from sec_a.t1",
        "create role grp_read",
        "create user analyst for login analyst",
        "create user reader for login reader",
        "create user norole without login",
        "grant select on schema::sec_a to grp_read",
        "alter role grp_read add member analyst",
        "grant insert on sec_a.t1 to analyst",
        "alter role db_datawriter add member reader",
    ];

    private ValueTask<IDatabaseConnection> OpenAsync(string database) =>
        new SqlServerDatabaseProvider().OpenAsync(
            new ConnectionProfile(Guid.NewGuid(), "security", DatabaseDialect.SqlServer, server.Host, server.Port, database, SqlServerFixture.UserName, null, null),
            SqlServerFixture.Password,
            CancellationToken.None);

    private static async Task RunAsync(IDatabaseConnection connection, string sql)
    {
        await using var run = await connection.ExecuteAsync(sql, [], CancellationToken.None);
        await run.ReadAllAsync(10, CancellationToken.None);
    }

    private async Task<(IDatabaseConnection Connection, ISecurityReader Reader)> SetUpAsync()
    {
        await using (var master = await OpenAsync("master"))
        {
            bool ready;
            await using (var probe = await master.ExecuteAsync("select 1 from sys.databases where name = 'sec_db'", [], CancellationToken.None))
                ready = (await probe.ReadAllAsync(10, CancellationToken.None)).Count > 0;
            if (!ready)
            {
                foreach (var statement in ServerSetup)
                    await RunAsync(master, statement);
                await using var db = await OpenAsync("sec_db");
                foreach (var statement in DatabaseSetup)
                    await RunAsync(db, statement);
            }
        }

        var connection = await OpenAsync("sec_db");
        return (connection, (ISecurityReader)connection);
    }

    [Fact(Skip = DockerGate.SkipReason, SkipUnless = nameof(DockerGate.Enabled), SkipType = typeof(DockerGate))]
    public async Task ReadRolesAsync_UsersRolesAndMemberships()
    {
        var (connection, reader) = await SetUpAsync();
        await using var _ = connection;
        var roles = (await reader.ReadRolesAsync(CancellationToken.None)).ToDictionary(r => r.Name);

        Assert.True(roles["grp_read"].IsGroup);
        Assert.False(roles["analyst"].IsGroup);
        Assert.True(roles["analyst"].CanLogin);
        Assert.False(roles["norole"].CanLogin);
        Assert.Equal(["grp_read"], roles["analyst"].MemberOf);
        Assert.Equal(["analyst"], roles["grp_read"].Members);
        Assert.Equal(["db_datawriter"], roles["reader"].MemberOf);
        Assert.DoesNotContain("dbo", roles.Keys);
        Assert.DoesNotContain("guest", roles.Keys);
    }

    [Fact(Skip = DockerGate.SkipReason, SkipUnless = nameof(DockerGate.Enabled), SkipType = typeof(DockerGate))]
    public async Task ListSchemasAsync_SystemSchemasExcluded()
    {
        var (connection, reader) = await SetUpAsync();
        await using var _ = connection;
        var schemas = await reader.ListSchemasAsync(CancellationToken.None);

        Assert.Contains("sec_a", schemas);
        Assert.DoesNotContain("sys", schemas);
        Assert.DoesNotContain("INFORMATION_SCHEMA", schemas);
        Assert.DoesNotContain("db_owner", schemas);
    }

    [Fact(Skip = DockerGate.SkipReason, SkipUnless = nameof(DockerGate.Enabled), SkipType = typeof(DockerGate))]
    public async Task ReadPrivilegesAsync_DirectInheritedFixedRoleAndNone()
    {
        var (connection, reader) = await SetUpAsync();
        await using var _ = connection;
        var analyst = (await reader.ReadPrivilegesAsync("analyst", ["sec_a"], CancellationToken.None)).ToDictionary(o => o.Name);

        Assert.Equal(["t1", "t2", "v1"], analyst.Keys.Order());
        Assert.Equal(ObjectKind.View, analyst["v1"].Kind);
        Assert.Equal(PrivilegeState.Granted, analyst["t1"].StateOf(PrivilegeKind.Insert));
        Assert.Equal(PrivilegeState.Inherited("grp_read"), analyst["t1"].StateOf(PrivilegeKind.Select));
        Assert.Equal(PrivilegeState.None, analyst["t2"].StateOf(PrivilegeKind.Insert));

        var writer = (await reader.ReadPrivilegesAsync("reader", ["sec_a"], CancellationToken.None)).ToDictionary(o => o.Name);
        Assert.Equal(PrivilegeState.Inherited("db_datawriter"), writer["t2"].StateOf(PrivilegeKind.Update));
        Assert.Equal(PrivilegeState.None, writer["t2"].StateOf(PrivilegeKind.Select));
    }

    [Fact(Skip = DockerGate.SkipReason, SkipUnless = nameof(DockerGate.Enabled), SkipType = typeof(DockerGate))]
    public async Task BuiltScript_Applied_PrivilegesMatchTheChanges()
    {
        var (connection, reader) = await SetUpAsync();
        await using var _ = connection;
        var before = (await reader.ReadPrivilegesAsync("norole", ["sec_a"], CancellationToken.None)).ToDictionary(o => o.Name);
        var set = new PrivilegeChangeSet("norole");
        set.Toggle(before["t2"].Key, PrivilegeKind.Update, before["t2"].StateOf(PrivilegeKind.Update));
        set.Toggle(before["t2"].Key, PrivilegeKind.Select, before["t2"].StateOf(PrivilegeKind.Select));

        foreach (var statement in PrivilegeScripts.Build(DatabaseDialect.SqlServer, "norole", set, "test").Statements)
            await RunAsync(connection, statement);
        var t2 = (await reader.ReadPrivilegesAsync("norole", ["sec_a"], CancellationToken.None)).Single(o => o.Name == "t2");
        Assert.Equal(PrivilegeState.Granted, t2.StateOf(PrivilegeKind.Update));
        Assert.Equal(PrivilegeState.Granted, t2.StateOf(PrivilegeKind.Select));

        await RunAsync(connection, "revoke select, update on sec_a.t2 from norole");
        Assert.Equal(PrivilegeState.None, (await reader.ReadPrivilegesAsync("norole", ["sec_a"], CancellationToken.None)).Single(o => o.Name == "t2").StateOf(PrivilegeKind.Update));
    }
}
