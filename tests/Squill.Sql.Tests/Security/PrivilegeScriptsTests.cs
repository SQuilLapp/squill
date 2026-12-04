using Squill.Core;
using Squill.Core.Security;
using Squill.Sql.Security;
using Xunit;

namespace Squill.Sql.Tests.Security;

public sealed class PrivilegeScriptsTests
{
    private static PrivilegeChangeSet Set(string role, params (string Schema, string Name, PrivilegeKind Kind, bool Granted)[] cells)
    {
        var set = new PrivilegeChangeSet(role);
        foreach (var c in cells)
        {
            set.Toggle(new PrivilegeObjectKey(c.Schema, c.Name, ObjectKind.Table), c.Kind, c.Granted ? PrivilegeState.Granted : PrivilegeState.None);
        }

        return set;
    }

    [Fact]
    public void Build_MySql_GoldenWithHostAndMergedPrivileges()
    {
        var set = Set("ana@10.0.0.1", ("shop", "orders", PrivilegeKind.Select, true), ("shop", "orders", PrivilegeKind.Update, true), ("shop", "items", PrivilegeKind.Delete, false));
        var script = PrivilegeScripts.Build(DatabaseDialect.MySql, "ana@10.0.0.1", set, "prod");

        Assert.Equal(
            "-- Role ana@10.0.0.1 . prod" + Environment.NewLine
            + "GRANT DELETE ON `shop`.`items` TO `ana`@`10.0.0.1`;" + Environment.NewLine
            + "REVOKE SELECT, UPDATE ON `shop`.`orders` FROM `ana`@`10.0.0.1`;",
            script.Text);
        Assert.Equal(2, script.Statements.Count);
    }

    [Fact]
    public void Build_MySql_NoHost_UsesPercent()
    {
        var script = PrivilegeScripts.Build(DatabaseDialect.MySql, "reader", Set("reader", ("db", "t", PrivilegeKind.Trigger, false)), "c");

        Assert.Equal(["GRANT TRIGGER ON `db`.`t` TO `reader`@`%`;"], script.Statements);
    }

    [Fact]
    public void Build_SqlServer_GrantsThenRevokes()
    {
        var script = PrivilegeScripts.Build(DatabaseDialect.SqlServer, "ana", Set("ana", ("dbo", "orders", PrivilegeKind.References, false), ("dbo", "order", PrivilegeKind.Select, true)), "prod");

        Assert.Equal(["GRANT REFERENCES ON [dbo].[orders] TO [ana];", "REVOKE SELECT ON [dbo].[order] FROM [ana];"], script.Statements);
    }

    [Fact]
    public void Build_NoChanges_Empty() => Assert.Equal(string.Empty, PrivilegeScripts.Build(DatabaseDialect.MySql, "a", new PrivilegeChangeSet("a"), "c").Text);

    [Theory]
    [InlineData(DatabaseDialect.MySql, PrivilegeKind.Truncate)]
    [InlineData(DatabaseDialect.SqlServer, PrivilegeKind.Truncate)]
    [InlineData(DatabaseDialect.SqlServer, PrivilegeKind.Trigger)]
    public void Build_UnsupportedPrivilege_Throws(DatabaseDialect dialect, PrivilegeKind kind) =>
        Assert.Throws<ArgumentException>(() => PrivilegeScripts.Build(dialect, "a", Set("a", ("s", "t", kind, false)), "c"));

    [Fact]
    public void Build_PostgreSql_Rejected() =>
        Assert.Throws<ArgumentException>(() => PrivilegeScripts.Build(DatabaseDialect.PostgreSql, "a", Set("a", ("s", "t", PrivilegeKind.Select, false)), "c"));
}
