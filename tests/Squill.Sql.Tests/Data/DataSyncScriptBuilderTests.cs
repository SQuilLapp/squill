using Squill.Core;
using Squill.Core.Data.Compare;
using Squill.Sql.Data;
using Xunit;

namespace Squill.Sql.Tests.Data;

public sealed class DataSyncScriptBuilderTests
{
    private static readonly string[] Cols = ["Id", "Name", "Bin", "At"];
    private static readonly int[] Key = [0];

    private static RowDifference Ins(params object?[] r) => new(RowDifferenceKind.OnlyInSource, r, null, []);
    private static RowDifference Del(params object?[] r) => new(RowDifferenceKind.OnlyInTarget, null, r, []);
    private static RowDifference Chg(object?[] s, object?[] t, params int[] changed) => new(RowDifferenceKind.Changed, s, t, changed);

    private static string Run(DatabaseDialect d, IEnumerable<RowDifference> diffs, DataSyncOptions? o = null) =>
        DataSyncScriptBuilder.Build(d, "dbo", "T", Cols, Key, diffs, o ?? new()).Text;

    private static readonly DateTime At = new(2024, 5, 6, 7, 8, 9, 500);

    public static TheoryData<DatabaseDialect, string> Golden => new()
    {
        { DatabaseDialect.SqlServer, "DELETE FROM [dbo].[T] WHERE [Id] = 3;\nUPDATE [dbo].[T] SET [Name] = N'x' WHERE [Id] = 1;\nINSERT INTO [dbo].[T] ([Id], [Name], [Bin], [At]) VALUES (2, N'O''Neil', 0x0A0B, '2024-05-06 07:08:09.5');\n" },
        { DatabaseDialect.PostgreSql, "DELETE FROM \"dbo\".\"T\" WHERE \"Id\" = 3;\nUPDATE \"dbo\".\"T\" SET \"Name\" = 'x' WHERE \"Id\" = 1;\nINSERT INTO \"dbo\".\"T\" (\"Id\", \"Name\", \"Bin\", \"At\") VALUES (2, 'O''Neil', '\\x0A0B', '2024-05-06 07:08:09.5');\n" },
        { DatabaseDialect.MySql, "DELETE FROM `dbo`.`T` WHERE `Id` = 3;\nUPDATE `dbo`.`T` SET `Name` = 'x' WHERE `Id` = 1;\nINSERT INTO `dbo`.`T` (`Id`, `Name`, `Bin`, `At`) VALUES (2, 'O''Neil', 0x0A0B, '2024-05-06 07:08:09.5');\n" },
        { DatabaseDialect.Sqlite, "DELETE FROM \"dbo\".\"T\" WHERE \"Id\" = 3;\nUPDATE \"dbo\".\"T\" SET \"Name\" = 'x' WHERE \"Id\" = 1;\nINSERT INTO \"dbo\".\"T\" (\"Id\", \"Name\", \"Bin\", \"At\") VALUES (2, 'O''Neil', X'0A0B', '2024-05-06 07:08:09.5');\n" },
        { DatabaseDialect.Oracle, "DELETE FROM \"dbo\".\"T\" WHERE \"Id\" = 3;\nUPDATE \"dbo\".\"T\" SET \"Name\" = 'x' WHERE \"Id\" = 1;\nINSERT INTO \"dbo\".\"T\" (\"Id\", \"Name\", \"Bin\", \"At\") VALUES (2, 'O''Neil', HEXTORAW('0A0B'), TIMESTAMP '2024-05-06 07:08:09.5');\n" },
    };

    [Theory]
    [MemberData(nameof(Golden))]
    public void Golden_DeleteUpdateInsert_InThatOrder(DatabaseDialect d, string expected)
    {
        var script = Run(d, [
            Ins(2, "O'Neil", new byte[] { 10, 11 }, At),
            Chg([1, "x", null, null], [1, "y", null, null], 1),
            Del(3, null, null, null)]);

        Assert.Equal(expected, script);
    }

    [Fact]
    public void NullKey_UsesIsNull_AndNullLiteral()
    {
        var script = Run(DatabaseDialect.Sqlite, [Chg([null, "a", null, null], [null, "b", null, null], 1), Ins(null, null, null, null)]);

        Assert.Equal("UPDATE \"dbo\".\"T\" SET \"Name\" = 'a' WHERE \"Id\" IS NULL;\nINSERT INTO \"dbo\".\"T\" (\"Id\", \"Name\", \"Bin\", \"At\") VALUES (NULL, NULL, NULL, NULL);\n", script);
    }

    [Fact]
    public void Inserts_AreBatched_At500_ExceptOnOracle()
    {
        var rows = Enumerable.Range(0, 501).Select(i => Ins(i, "n", null, null)).ToList();

        Assert.Equal(2, Run(DatabaseDialect.PostgreSql, rows).Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);
        Assert.Equal(501, Run(DatabaseDialect.Oracle, rows).Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);
    }

    [Fact]
    public void Deletes_CanBeExcluded()
    {
        var r = DataSyncScriptBuilder.Build(DatabaseDialect.PostgreSql, null, "T", Cols, Key, [Del(1, null, null, null)], new DataSyncOptions { IncludeDeletes = false });

        Assert.Equal("", r.Text);
        Assert.Equal(0, r.ChangeCount);
    }

    [Fact]
    public void IdentityInsert_WrapsInsertsOnSqlServerOnly()
    {
        var o = new DataSyncOptions { IdentityInsert = true };
        var ss = Run(DatabaseDialect.SqlServer, [Ins(1, "a", null, null)], o);
        var pg = Run(DatabaseDialect.PostgreSql, [Ins(1, "a", null, null)], o);

        Assert.StartsWith("SET IDENTITY_INSERT [dbo].[T] ON;\nINSERT", ss, StringComparison.Ordinal);
        Assert.EndsWith("SET IDENTITY_INSERT [dbo].[T] OFF;\n", ss, StringComparison.Ordinal);
        Assert.DoesNotContain("IDENTITY", pg, StringComparison.Ordinal);
    }

    [Fact]
    public void MySql_DoublesBackslashes_AndBooleansFollowTheDialect()
    {
        Assert.Contains("'a\\\\b', TRUE", Run(DatabaseDialect.MySql, [Ins(1, "a\\b", true, null)]), StringComparison.Ordinal);
        Assert.Contains("N'a\\b', 1", Run(DatabaseDialect.SqlServer, [Ins(1, "a\\b", true, null)]), StringComparison.Ordinal);
    }

    [Fact]
    public void OversizedLiteral_Fails()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Run(DatabaseDialect.Sqlite, [Ins(1, new string('x', 1_048_577), null, null)]));

        Assert.Contains("larger than", ex.Message, StringComparison.Ordinal);
    }
}
