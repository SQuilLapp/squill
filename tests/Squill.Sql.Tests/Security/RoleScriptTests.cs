using Squill.Core;
using Squill.Core.Security;
using Squill.Sql.Security;
using Xunit;

namespace Squill.Sql.Tests.Security;

public sealed class RoleScriptTests
{
    private static string Text(DatabaseDialect d, params RoleChange[] c) => RoleScript.Build(d, c).Text;

    [Fact]
    public void Postgres_CreateLoginRole_GoldenAndMasked()
    {
        var c = new RoleChange(RoleChangeKind.Create, "Ana") { CanLogin = true, Password = "p'w", CreateDb = true, ConnectionLimit = 5, ValidUntil = new DateTime(2027, 1, 2, 3, 4, 5) };

        Assert.Equal("CREATE ROLE \"Ana\" WITH LOGIN PASSWORD '********' CREATEDB VALID UNTIL '2027-01-02T03:04:05' CONNECTION LIMIT 5;", Text(DatabaseDialect.PostgreSql, c));
        Assert.Contains("PASSWORD 'p''w'", RoleScript.BuildExecutable(DatabaseDialect.PostgreSql, [c]).Text);
    }

    [Fact]
    public void Postgres_AlterDropAndMembership_Golden()
    {
        Assert.Equal(
            "ALTER ROLE \"r\" WITH NOLOGIN NOSUPERUSER;" + Environment.NewLine + "DROP ROLE \"r\";" + Environment.NewLine + "GRANT \"g\" TO \"r\";" + Environment.NewLine + "REVOKE \"g\" FROM \"r\";",
            Text(
                DatabaseDialect.PostgreSql,
                new RoleChange(RoleChangeKind.Alter, "r") { CanLogin = false, Superuser = false },
                new RoleChange(RoleChangeKind.Drop, "r"),
                new RoleChange(RoleChangeKind.AddMember, "g") { Member = "r" },
                new RoleChange(RoleChangeKind.RemoveMember, "g") { Member = "r" }));
        Assert.Equal("CREATE ROLE \"g\";", Text(DatabaseDialect.PostgreSql, new RoleChange(RoleChangeKind.Create, "g")));
    }

    [Fact]
    public void MySql_UserRoleAndMembership_Golden()
    {
        Assert.Equal(
            "CREATE USER `bob`@`10.%` IDENTIFIED BY '********' WITH MAX_USER_CONNECTIONS 3;" + Environment.NewLine
            + "CREATE ROLE `staff`;" + Environment.NewLine
            + "ALTER USER `bob`@`%` IDENTIFIED BY '********';" + Environment.NewLine
            + "GRANT `staff` TO `bob`@`%`;" + Environment.NewLine
            + "REVOKE `staff` FROM `bob`@`%`;" + Environment.NewLine
            + "DROP USER `bob`@`%`;",
            Text(
                DatabaseDialect.MySql,
                new RoleChange(RoleChangeKind.Create, "bob") { Password = "x", Host = "10.%", ConnectionLimit = 3 },
                new RoleChange(RoleChangeKind.Create, "staff") { CanLogin = false },
                new RoleChange(RoleChangeKind.Alter, "bob") { Password = "x" },
                new RoleChange(RoleChangeKind.AddMember, "staff") { Member = "bob" },
                new RoleChange(RoleChangeKind.RemoveMember, "staff") { Member = "bob" },
                new RoleChange(RoleChangeKind.Drop, "bob")));
    }

    [Fact]
    public void MySql_BackslashInPassword_IsEscapedAndNoteIsAdded()
    {
        var script = RoleScript.BuildExecutable(DatabaseDialect.MySql, [new RoleChange(RoleChangeKind.Create, "u") { Password = "a\\'b" }]);

        Assert.Equal("CREATE USER `u`@`%` IDENTIFIED BY 'a\\\\''b';", script.Text);
        Assert.Single(script.Notes);
    }

    [Fact]
    public void SqlServer_LoginUserRoleAndMembership_Golden()
    {
        Assert.Equal(
            "CREATE LOGIN [al] WITH PASSWORD = '********';" + Environment.NewLine
            + "CREATE USER [al] FOR LOGIN [al];" + Environment.NewLine
            + "ALTER SERVER ROLE [sysadmin] ADD MEMBER [al];" + Environment.NewLine
            + "CREATE ROLE [rd];" + Environment.NewLine
            + "ALTER LOGIN [al] WITH PASSWORD = '********';" + Environment.NewLine
            + "ALTER LOGIN [al] DISABLE;" + Environment.NewLine
            + "ALTER ROLE [rd] ADD MEMBER [al];" + Environment.NewLine
            + "ALTER ROLE [rd] DROP MEMBER [al];" + Environment.NewLine
            + "DROP USER [al];" + Environment.NewLine
            + "DROP LOGIN [al];" + Environment.NewLine
            + "DROP ROLE [rd];",
            Text(
                DatabaseDialect.SqlServer,
                new RoleChange(RoleChangeKind.Create, "al") { CanLogin = true, Password = "pw", Superuser = true },
                new RoleChange(RoleChangeKind.Create, "rd") { CanLogin = false },
                new RoleChange(RoleChangeKind.Alter, "al") { Password = "pw", CanLogin = false },
                new RoleChange(RoleChangeKind.AddMember, "rd") { Member = "al" },
                new RoleChange(RoleChangeKind.RemoveMember, "rd") { Member = "al" },
                new RoleChange(RoleChangeKind.Drop, "al") { CanLogin = true },
                new RoleChange(RoleChangeKind.Drop, "rd")));
    }

    [Theory]
    [InlineData(DatabaseDialect.Sqlite)]
    [InlineData(DatabaseDialect.Oracle)]
    public void UnsupportedDialect_IsEmpty(DatabaseDialect d)
    {
        Assert.False(RoleScript.IsSupported(d));
        Assert.Equal(0, RoleScript.Build(d, [new RoleChange(RoleChangeKind.Create, "r")]).ChangeCount);
    }

    [Theory]
    [InlineData(DatabaseDialect.PostgreSql)]
    [InlineData(DatabaseDialect.MySql)]
    [InlineData(DatabaseDialect.SqlServer)]
    public void Preview_NeverContainsThePassword(DatabaseDialect d)
    {
        var text = RoleScript.Build(d, [new RoleChange(RoleChangeKind.Create, "u") { CanLogin = true, Password = "S3cr3t" }, new RoleChange(RoleChangeKind.Alter, "u") { Password = "S3cr3t" }]).Text;

        Assert.DoesNotContain("S3cr3t", text);
        Assert.Contains("'********'", text);
    }

    [Fact]
    public void Membership_WithoutMember_Throws() =>
        Assert.Throws<ArgumentException>(() => Text(DatabaseDialect.PostgreSql, new RoleChange(RoleChangeKind.AddMember, "g")));
}
