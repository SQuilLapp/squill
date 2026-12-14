using Squill.Core;
using Squill.Core.Security;
using Squill.Sql.Security;
using Xunit;

namespace Squill.Data.MySql.Tests;

public sealed class SecurityReaderTests(MySqlFixture server) : IClassFixture<MySqlFixture>
{
    private const string Setup = """
        create database sec_a;
        create table sec_a.t1(id int);
        create table sec_a.t2(id int);
        create view sec_a.v1 as select id from sec_a.t1;
        create role 'grp_read';
        create user 'analyst'@'%' identified by 'pw1';
        create user 'reader'@'%' identified by 'pw2';
        grant select on sec_a.* to 'grp_read';
        grant grp_read to 'analyst'@'%';
        grant insert on sec_a.t1 to 'analyst'@'%';
        grant select on squill.* to 'reader'@'%';
        """;

    private ValueTask<IDatabaseConnection> OpenAsync(string user = MySqlFixture.UserName, string password = MySqlFixture.Password) =>
        new MySqlDatabaseProvider().OpenAsync(
            new ConnectionProfile(Guid.NewGuid(), "security", DatabaseDialect.MySql, server.Host, server.Port, MySqlFixture.Database, user, null, null),
            password,
            CancellationToken.None);

    private static async Task RunAsync(IDatabaseConnection connection, string sql)
    {
        await using var run = await connection.ExecuteAsync(sql, [], CancellationToken.None);
        await run.ReadAllAsync(10, CancellationToken.None);
    }

    private async Task<(IDatabaseConnection Connection, ISecurityReader Reader)> SetUpAsync()
    {
        var connection = await OpenAsync();
        bool ready;
        await using (var probe = await connection.ExecuteAsync("select 1 from information_schema.schemata where schema_name = 'sec_a'", [], CancellationToken.None))
            ready = (await probe.ReadAllAsync(10, CancellationToken.None)).Count > 0;
        if (!ready)
            foreach (var statement in Setup.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                await RunAsync(connection, statement);
        return (connection, (ISecurityReader)connection);
    }

    [Fact(Skip = DockerGate.SkipReason, SkipUnless = nameof(DockerGate.Enabled), SkipType = typeof(DockerGate))]
    public async Task ReadRolesAsync_UsersRolesAndMemberships()
    {
        if (MySqlFixture.IsMariaDb)
            return;
        var (connection, reader) = await SetUpAsync();
        await using var _ = connection;
        var roles = (await reader.ReadRolesAsync(CancellationToken.None)).Where(r => r.Host == "%").ToDictionary(r => r.Name);

        Assert.True(roles["grp_read"].IsGroup);
        Assert.False(roles["analyst"].IsGroup);
        Assert.Equal(["grp_read"], roles["analyst"].MemberOf);
        Assert.Equal(["analyst"], roles["grp_read"].Members);
        Assert.True(roles["root"].IsSuperuser);
        Assert.DoesNotContain(roles.Keys, n => n.StartsWith("mysql.", StringComparison.Ordinal));
    }

    [Fact(Skip = DockerGate.SkipReason, SkipUnless = nameof(DockerGate.Enabled), SkipType = typeof(DockerGate))]
    public async Task ReadPrivilegesAsync_DirectInheritedAndNone()
    {
        if (MySqlFixture.IsMariaDb)
            return;
        var (connection, reader) = await SetUpAsync();
        await using var _ = connection;
        var objects = (await reader.ReadPrivilegesAsync("analyst", ["sec_a"], CancellationToken.None)).ToDictionary(o => o.Name);

        Assert.Equal(["t1", "t2", "v1"], objects.Keys.Order());
        Assert.Equal(ObjectKind.View, objects["v1"].Kind);
        Assert.Equal(PrivilegeState.Granted, objects["t1"].StateOf(PrivilegeKind.Insert));
        Assert.Equal(PrivilegeState.Inherited("grp_read"), objects["t1"].StateOf(PrivilegeKind.Select));
        Assert.Equal(PrivilegeState.Inherited("grp_read"), objects["v1"].StateOf(PrivilegeKind.Select));
        Assert.Equal(PrivilegeState.None, objects["t2"].StateOf(PrivilegeKind.Insert));
        Assert.All(await reader.ReadPrivilegesAsync("reader", ["sec_a"], CancellationToken.None), o => Assert.Equal(PrivilegeState.None, o.StateOf(PrivilegeKind.Select)));
    }

    [Fact(Skip = DockerGate.SkipReason, SkipUnless = nameof(DockerGate.Enabled), SkipType = typeof(DockerGate))]
    public async Task ListSchemasAsync_SystemSchemasExcluded()
    {
        var (connection, reader) = await SetUpAsync();
        await using var _ = connection;
        var schemas = await reader.ListSchemasAsync(CancellationToken.None);

        Assert.Contains("sec_a", schemas);
        Assert.DoesNotContain("mysql", schemas);
        Assert.DoesNotContain("information_schema", schemas);
    }

    [Fact(Skip = DockerGate.SkipReason, SkipUnless = nameof(DockerGate.Enabled), SkipType = typeof(DockerGate))]
    public async Task BuiltScript_Applied_PrivilegesMatchTheChanges()
    {
        if (MySqlFixture.IsMariaDb)
            return;
        var (connection, reader) = await SetUpAsync();
        await using var _ = connection;
        var before = (await reader.ReadPrivilegesAsync("reader", ["sec_a"], CancellationToken.None)).ToDictionary(o => o.Name);
        var set = new PrivilegeChangeSet("reader");
        set.Toggle(before["t2"].Key, PrivilegeKind.Update, before["t2"].StateOf(PrivilegeKind.Update));
        set.Toggle(before["t2"].Key, PrivilegeKind.Select, before["t2"].StateOf(PrivilegeKind.Select));

        foreach (var statement in PrivilegeScripts.Build(DatabaseDialect.MySql, "reader", set, "test").Statements)
            await RunAsync(connection, statement);
        var t2 = (await reader.ReadPrivilegesAsync("reader", ["sec_a"], CancellationToken.None)).Single(o => o.Name == "t2");
        Assert.Equal(PrivilegeState.Granted, t2.StateOf(PrivilegeKind.Update));
        Assert.Equal(PrivilegeState.Granted, t2.StateOf(PrivilegeKind.Select));

        await RunAsync(connection, "revoke select, update on sec_a.t2 from 'reader'@'%'");
        Assert.Equal(PrivilegeState.None, (await reader.ReadPrivilegesAsync("reader", ["sec_a"], CancellationToken.None)).Single(o => o.Name == "t2").StateOf(PrivilegeKind.Update));
    }

    [Fact(Skip = DockerGate.SkipReason, SkipUnless = nameof(DockerGate.Enabled), SkipType = typeof(DockerGate))]
    public async Task ReadRolesAsync_LoginWithoutRightOnMysqlUser_SecurityUnavailable()
    {
        if (MySqlFixture.IsMariaDb)
            return;
        var (admin, _) = await SetUpAsync();
        await using var __ = admin;
        await using var plain = await OpenAsync("reader", "pw2");
        var reader = (ISecurityReader)plain;

        var ex = await Assert.ThrowsAsync<SecurityUnavailableException>(async () => await reader.ReadRolesAsync(CancellationToken.None));
        Assert.Equal("security.permission", ex.MessageCode);
    }
}
