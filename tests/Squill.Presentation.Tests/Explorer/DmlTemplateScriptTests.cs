using Squill.Core;
using Squill.Presentation.Explorer;
using Xunit;

namespace Squill.Presentation.Tests.Explorer;

public sealed class DmlTemplateScriptTests
{
    private static readonly TableInfo Table = new("dbo", "order item", TableKind.Table,
    [
        new ColumnDefinition("order id", "int", false, true, null),
        new ColumnDefinition("line", "int", false, true, null),
        new ColumnDefinition("qty", "int", true, false, null),
        new ColumnDefinition("total", "int", true, false, null, IsGenerated: true),
    ], [], []);

    [Fact]
    public void Update_UsesCompositeKeyAndSkipsGeneratedColumns() =>
        Assert.Equal("UPDATE [dbo].[order item]\nSET [qty] = :qty\nWHERE [order id] = :order_id AND [line] = :line;", DmlTemplateScript.Build(DmlTemplateKind.Update, DatabaseDialect.SqlServer, Table));

    [Fact]
    public void Insert_Delete_Select()
    {
        Assert.Equal("INSERT INTO `dbo`.`order item` (`order id`, `line`, `qty`)\nVALUES (:order_id, :line, :qty);", DmlTemplateScript.Build(DmlTemplateKind.Insert, DatabaseDialect.MySql, Table));
        Assert.Equal("DELETE FROM \"dbo\".\"order item\"\nWHERE \"order id\" = :order_id AND \"line\" = :line;", DmlTemplateScript.Build(DmlTemplateKind.Delete, DatabaseDialect.Sqlite, Table));
        Assert.StartsWith("SELECT \"order id\", \"line\", \"qty\", \"total\"\nFROM", DmlTemplateScript.Build(DmlTemplateKind.Select, DatabaseDialect.Sqlite, Table));
    }
}
