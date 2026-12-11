using Squill.Core;
using Squill.Core.Editing;
using Squill.Presentation.Results;
using Xunit;

namespace Squill.Presentation.Tests.Results;

public sealed class RowTextFormatsTests
{
    private sealed class MemorySource(string[] names, object?[][] rows) : IGridDataSource
    {
        public IReadOnlyList<ColumnInfo> Columns { get; } = [.. names.Select((n, i) => new ColumnInfo(n, "t", typeof(object), true, i))];
        public long RowCount => rows.Length;
        public bool IsComplete => true;
        public bool IsTruncated => false;
        public object? GetCell(long row, int column) => rows[row][column];
        public event EventHandler? Changed { add { } remove { } }
    }

    private static readonly MemorySource Data = new(["id", "name", "note"], [[1, "O'Neil", null], [2, "a|b", "x\ny"]]);

    private static GridSelection All()
    {
        var s = new GridSelection();
        s.SelectAll(Data.RowCount, 3);
        return s;
    }

    private static EditTarget Target()
    {
        var info = new TableInfo("s", "person", TableKind.Table, [], [], []);
        EditColumn[] columns =
        [
            new(0, new ColumnDefinition("id", "int", false, true, null)),
            new(1, new ColumnDefinition("name", "text", true, false, null)),
        ];
        return new EditTarget("s", "person", columns, ["id"], info);
    }

    private static string Text(RowTextFormat f, DatabaseDialect d = DatabaseDialect.PostgreSql, EditTarget? t = null, GridSelection? s = null) =>
        RowTextFormats.Format(f, s ?? All(), Data, d, t).Text;

    [Fact]
    public void Csv_QuotesAndLeavesNullEmpty() =>
        Assert.Equal("id,name,note\r\n1,O'Neil,\r\n2,a|b,\"x\ny\"\r\n", Text(RowTextFormat.Csv));

    [Fact]
    public void Json_IsArrayOfObjectsWithNull()
    {
        var json = Text(RowTextFormat.Json);
        Assert.Contains("\"name\": \"O\\u0027Neil\"", json);
        Assert.Contains("\"note\": null", json);
        Assert.StartsWith("[", json);
    }

    [Fact]
    public void Markdown_EscapesPipesAndNewlines() =>
        Assert.Equal("| id | name | note |\n| --- | --- | --- |\n| 1 | O'Neil |  |\n| 2 | a\\|b | x<br>y |\n", Text(RowTextFormat.Markdown));

    [Fact]
    public void Insert_WithoutTarget_UsesPlaceholderTable() =>
        Assert.Equal("INSERT INTO table_name (\"id\", \"name\", \"note\") VALUES (1, 'O''Neil', NULL);\nINSERT INTO table_name (\"id\", \"name\", \"note\") VALUES (2, 'a|b', 'x\ny');\n", Text(RowTextFormat.Insert));

    [Fact]
    public void Insert_WithTarget_UsesMappedColumnsOnly() =>
        Assert.StartsWith("INSERT INTO \"s\".\"person\" (\"id\", \"name\") VALUES (1, 'O''Neil');", Text(RowTextFormat.Insert, t: Target()));

    [Fact]
    public void Update_And_Delete_KeyOnPrimaryKey()
    {
        Assert.StartsWith("UPDATE [s].[person] SET [name] = N'O''Neil' WHERE [id] = 1;", Text(RowTextFormat.Update, DatabaseDialect.SqlServer, Target()));
        Assert.StartsWith("DELETE FROM `s`.`person` WHERE `id` = 1;", Text(RowTextFormat.Delete, DatabaseDialect.MySql, Target()));
    }

    [Fact]
    public void Update_And_Delete_AreDisabledWithoutKnownTable()
    {
        Assert.False(RowTextFormats.IsAvailable(RowTextFormat.Update, null));
        Assert.False(RowTextFormats.IsAvailable(RowTextFormat.Delete, null));
        Assert.True(RowTextFormats.IsAvailable(RowTextFormat.Insert, null));
        Assert.Equal("", Text(RowTextFormat.Delete));
    }

    [Fact]
    public void SqlInList_UsesFirstSelectedColumn()
    {
        var s = new GridSelection();
        s.SelectCell(0, 1, false);
        s.SelectCell(1, 2, true);
        Assert.Equal("('O''Neil', 'a|b')", Text(RowTextFormat.SqlInList, s: s));
    }

    [Theory]
    [InlineData(DatabaseDialect.PostgreSql, "'\\xCAFE'", "TRUE")]
    [InlineData(DatabaseDialect.MySql, "0xCAFE", "TRUE")]
    [InlineData(DatabaseDialect.SqlServer, "0xCAFE", "1")]
    [InlineData(DatabaseDialect.Sqlite, "X'CAFE'", "1")]
    [InlineData(DatabaseDialect.Oracle, "HEXTORAW('CAFE')", "1")]
    public void Literal_BinaryAndBoolean_PerDialect(DatabaseDialect d, string binary, string boolean)
    {
        var c = new ColumnInfo("c", "t", typeof(object), true, 0);
        Assert.Equal(binary, RowTextFormats.Literal(new byte[] { 0xCA, 0xFE }, c, d));
        Assert.Equal(boolean, RowTextFormats.Literal(true, c, d));
    }

    [Fact]
    public void Literal_Dates_NullAndBackslashes()
    {
        var c = new ColumnInfo("c", "t", typeof(object), true, 0);
        var when = new DateTime(2024, 5, 6, 7, 8, 9);
        Assert.Equal("'2024-05-06 07:08:09'", RowTextFormats.Literal(when, c, DatabaseDialect.PostgreSql));
        Assert.Equal("TIMESTAMP '2024-05-06 07:08:09'", RowTextFormats.Literal(when, c, DatabaseDialect.Oracle));
        Assert.Equal("DATE '2024-05-06'", RowTextFormats.Literal(new DateOnly(2024, 5, 6), c, DatabaseDialect.Oracle));
        Assert.Equal("NULL", RowTextFormats.Literal(null, c, DatabaseDialect.Sqlite));
        Assert.Equal("'a\\\\b'", RowTextFormats.Literal("a\\b", c, DatabaseDialect.MySql));
        Assert.Equal("1.5", RowTextFormats.Literal(1.5m, c, DatabaseDialect.Sqlite));
    }

    [Fact]
    public void Format_CapsAtMaxRows()
    {
        var many = new MemorySource(["a"], [.. Enumerable.Range(0, RowTextFormats.MaxRows + 5).Select(i => new object?[] { i })]);
        var s = new GridSelection();
        s.SelectAll(many.RowCount, 1);
        var r = RowTextFormats.Format(RowTextFormat.Insert, s, many, DatabaseDialect.Sqlite, null);
        Assert.True(r.Capped);
        Assert.Equal(RowTextFormats.MaxRows, r.Rows);
        Assert.Equal(RowTextFormats.MaxRows, r.Text.Count(ch => ch == '\n'));
        Assert.False(RowTextFormats.Format(RowTextFormat.Insert, All(), Data, DatabaseDialect.Sqlite, null).Capped);
    }

    [Fact]
    public void Tsv_MatchesToTsv() =>
        Assert.Equal(All().ToTsv(Data), Text(RowTextFormat.Tsv));
}
