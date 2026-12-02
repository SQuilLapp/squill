using System.Globalization;
using Squill.Core;
using Squill.Presentation.Import;
using Squill.Presentation.TestData;
using Xunit;

namespace Squill.Presentation.Tests.TestData;

public sealed class TestDataGeneratorTests
{
    private static readonly ColumnDefinition[] Columns =
    [
        new("id", "int", false, true, null, IsAutoIncrement: true),
        new("code", "int", false, false, null),
        new("email", "varchar(40)", false, false, null),
        new("label", "varchar(10)", true, false, null),
        new("price", "decimal(5,2)", false, false, null),
        new("level", "tinyint", false, false, null),
        new("born", "date", false, false, null),
        new("seen_at", "timestamp", false, false, null),
        new("active", "boolean", false, false, null),
        new("token", "uuid", false, false, null),
        new("extra", "jsonb", false, false, null),
        new("photo", "bytea", false, false, null),
        new("total", "int", false, false, null, IsGenerated: true),
        new("tags", "text[]", true, false, null),
    ];

    private static readonly TableInfo Table = new(null, "people", TableKind.Table, Columns, [new IndexInfo("ux_email", true, ["email"]), new IndexInfo("ux_code", true, ["code"])], []);

    private static TestDataGenerator Make(int seed = 7, params TestDataColumnSetting[] settings) =>
        new(Table, new TestDataOptions { Seed = seed, Settings = settings });

    [Fact]
    public void NextRow_sameSeed_givesTheSameRows()
    {
        var a = Make();
        var b = Make();
        for (var i = 0; i < 50; i++)
            Assert.Equal(a.NextRow(), b.NextRow());
        Assert.NotEqual(Make(8).NextRow(), Make(7).NextRow());
    }

    [Fact]
    public void NextRow_skipsIdentityGeneratedAndOptionalUnsupportedColumns()
    {
        var names = Make().ColumnNames;
        Assert.DoesNotContain("id", names);
        Assert.DoesNotContain("total", names);
        Assert.DoesNotContain("tags", names);
        Assert.Equal(11, names.Count);
    }

    [Fact]
    public void NextRow_everyValueConvertsToItsColumnType()
    {
        var g = Make();
        for (var r = 0; r < 200; r++)
        {
            var row = g.NextRow();
            for (var c = 0; c < row.Length; c++)
            {
                var column = Columns.First(x => x.Name == g.ColumnNames[c]);
                var converted = ValueConverter.Convert(row[c], column, ImportFormat.Default);
                Assert.True(converted.Issue is null, $"{column.Name}: {row[c]} -> {converted.Issue?.Message}");
            }
        }
    }

    [Fact]
    public void NextRow_respectsLengthsRangesAndScale()
    {
        var g = Make();
        var names = g.ColumnNames.ToList();
        for (var r = 0; r < 500; r++)
        {
            var row = g.NextRow();
            Assert.True(row[names.IndexOf("email")]!.Length <= 40);
            Assert.True((row[names.IndexOf("label")] ?? string.Empty).Length <= 10);
            Assert.InRange(decimal.Parse(row[names.IndexOf("price")]!, CultureInfo.InvariantCulture), 0m, 999.99m);
            Assert.InRange(int.Parse(row[names.IndexOf("level")]!, CultureInfo.InvariantCulture), 1, 100);
            Assert.Contains('@', row[names.IndexOf("email")]!);
        }
    }

    [Fact]
    public void NextRow_uniqueColumnsNeverRepeat()
    {
        var g = Make();
        var names = g.ColumnNames.ToList();
        var codes = new HashSet<string?>();
        var emails = new HashSet<string?>();
        for (var r = 0; r < 5000; r++)
        {
            var row = g.NextRow();
            Assert.True(codes.Add(row[names.IndexOf("code")]));
            Assert.True(emails.Add(row[names.IndexOf("email")]));
        }
    }

    [Fact]
    public void NextRow_nullRatio_appliesToNullableColumnsOnly()
    {
        var all = Make(1, new TestDataColumnSetting("label") { NullRatio = 1 });
        var none = Make(1, new TestDataColumnSetting("label") { NullRatio = 0 });
        var i = all.ColumnNames.ToList().IndexOf("label");
        for (var r = 0; r < 100; r++)
        {
            var row = all.NextRow();
            Assert.Null(row[i]);
            Assert.All(row.Where((_, c) => c != i), Assert.NotNull);
            Assert.NotNull(none.NextRow()[i]);
        }
    }

    [Fact]
    public void NextRow_foreignKeyColumnsTakeParentValues()
    {
        var table = new TableInfo(null, "orders", TableKind.Table,
            [new("id", "int", false, true, null), new("customer_id", "int", false, false, null), new("region", "varchar(5)", false, false, null), new("note", "text", true, false, null)],
            [], [new ForeignKeyInfo("fk_c", ["customer_id", "region"], null, "customers", ["id", "region"])]);
        IReadOnlyList<string?[]> parents = [["10", "EU"], ["20", "US"]];
        var g = new TestDataGenerator(table, new TestDataOptions { ForeignKeyValues = new Dictionary<string, IReadOnlyList<string?[]>> { ["fk_c"] = parents } });
        var names = g.ColumnNames.ToList();
        var seen = new HashSet<string>();
        for (var r = 0; r < 100; r++)
        {
            var row = g.NextRow();
            var pair = $"{row[names.IndexOf("customer_id")]}/{row[names.IndexOf("region")]}";
            Assert.True(pair is "10/EU" or "20/US");
            seen.Add(pair);
        }

        Assert.Equal(2, seen.Count);
    }

    [Fact]
    public void Constructor_emptyParentForRequiredKey_throws()
    {
        var table = new TableInfo(null, "orders", TableKind.Table,
            [new("customer_id", "int", false, false, null)], [], [new ForeignKeyInfo("fk_c", ["customer_id"], null, "customers", ["id"])]);
        var ex = Assert.Throws<InvalidOperationException>(() => new TestDataGenerator(table, new TestDataOptions()));
        Assert.Contains("customers", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void NextRow_emptyParentForNullableKey_givesNull()
    {
        var table = new TableInfo(null, "orders", TableKind.Table,
            [new("customer_id", "int", true, false, null)], [], [new ForeignKeyInfo("fk_c", ["customer_id"], null, "customers", ["id"])]);
        Assert.Null(new TestDataGenerator(table, new TestDataOptions()).NextRow()[0]);
    }

    [Fact]
    public void Constructor_requiredUnsupportedColumn_throws() =>
        Assert.Throws<InvalidOperationException>(() => new TestDataGenerator(
            new TableInfo(null, "t", TableKind.Table, [new("tags", "text[]", false, false, null)], [], []), new TestDataOptions()));

    [Theory]
    [InlineData("e_mail", "text", TestDataKind.Email)]
    [InlineData("first_name", "varchar(20)", TestDataKind.Name)]
    [InlineData("City", "text", TestDataKind.City)]
    [InlineData("phone_number", "text", TestDataKind.Phone)]
    [InlineData("website_url", "text", TestDataKind.Url)]
    [InlineData("comment", "text", TestDataKind.Text)]
    [InlineData("n", "bigint", TestDataKind.WholeNumber)]
    public void KindFor_usesTypeAndNameHints(string name, string type, TestDataKind expected) =>
        Assert.Equal(expected, TestDataGenerator.KindFor(new ColumnDefinition(name, type, true, false, null)));
}
