using System.Globalization;
using ClickHouse.Client.Numerics;
using Squill.Core;
using Xunit;

namespace Squill.Data.ClickHouse.Tests;

public sealed class ClickHouseUnitTests
{
    private static QueryParameter P(string name, object? value) => new(name, value);

    private static readonly int[] Numbers = [1, 2];

    private static string Rewrite(string sql, params QueryParameter[] parameters) => ClickHouseParameters.Rewrite(sql, parameters);

    [Theory]
    [InlineData("insert into t values (1)", true)]
    [InlineData("  INSERT INTO t VALUES (1)", true)]
    [InlineData("-- note\n/* x */ Update t set a = 1", true)]
    [InlineData("\r\n\tdelete from t where 1", true)]
    [InlineData("select 1", false)]
    [InlineData("with a as (select 1) select * from a", false)]
    [InlineData("create table t (a Int8) engine = Memory", false)]
    [InlineData("-- insert\nselect 1", false)]
    [InlineData("", false)]
    public void IsWrite_ReadsTheFirstKeywordAfterCommentsAndWhitespace(string sql, bool expected) =>
        Assert.Equal(expected, ClickHouseStatements.IsWrite(sql));

    [Theory]
    [InlineData("select 1 format JSON", "select 1")]
    [InlineData("select 1 FORMAT TabSeparated;", "select 1")]
    [InlineData("select 1\nformat CSVWithNames  ;\n", "select 1")]
    [InlineData("select 1", "select 1")]
    [InlineData("select 'format JSON'", "select 'format JSON'")]
    [InlineData("insert into t format Values (1)", "insert into t format Values (1)")]
    [InlineData("insert into t format CSV", "insert into t format CSV")]
    public void StripFormat_RemovesATrailingFormatClauseOfASelect(string sql, string expected) =>
        Assert.Equal(expected, ClickHouseStatements.StripFormat(sql));

    [Fact]
    public void Rewrite_TypesEachPlaceholderFromItsValue()
    {
        var sql = Rewrite("select @a, @b, @c, @d, @e", P("a", "x"), P("b", 1L), P("c", 1.5), P("d", 2.5m), P("e", true));

        Assert.Equal("select {a:String}, {b:Int64}, {c:Float64}, {d:Decimal(38, 9)}, {e:Bool}", sql);
    }

    [Fact]
    public void Rewrite_DateTimeAndNull_UseDateTime64AndNullableString()
    {
        Assert.Equal("{a:DateTime64(3)} {b:Nullable(String)}", Rewrite("@a @b", P("a", DateTime.UnixEpoch), P("b", null)));
    }

    [Fact]
    public void Rewrite_LeavesLiteralsCommentsAndUnknownNamesAlone()
    {
        var sql = Rewrite("select '@a', \"@a\", `@a` -- @a\n, /* @a */ @a, @other", P("a", 1));

        Assert.Equal("select '@a', \"@a\", `@a` -- @a\n, /* @a */ {a:Int32}, @other", sql);
    }

    [Fact]
    public void Rewrite_EscapedQuoteDoesNotEndTheLiteral()
    {
        Assert.Equal("select 'it''s @a', 'x\\' @a', {a:Int32}", Rewrite("select 'it''s @a', 'x\\' @a', @a", P("a", 1)));
    }

    [Fact]
    public void Rewrite_WithoutParameters_ReturnsTheTextUnchanged()
    {
        Assert.Equal("select @a", Rewrite("select @a"));
    }

    [Fact]
    public void Convert_DecimalThatFits_IsDecimal()
    {
        Assert.Equal(12.345m, ClickHouseValues.Convert(new ClickHouseDecimal(12.345m)));
    }

    [Fact]
    public void Convert_DecimalTooBig_IsInvariantText()
    {
        var big = ClickHouseDecimal.Parse("1" + new string('0', 40) + ".5", CultureInfo.InvariantCulture);

        Assert.Equal(typeof(string), ClickHouseValues.Convert(big).GetType());
    }

    [Fact]
    public void Convert_ArrayTupleAndMap_AreClickHouseText()
    {
        Assert.Equal("[1, 2]", ClickHouseValues.Convert(Numbers));
        Assert.Equal("(1, 'a\\'b')", ClickHouseValues.Convert(Tuple.Create(1, "a'b")));
        Assert.Equal("{'k': 1}", ClickHouseValues.Convert(new Dictionary<string, int> { ["k"] = 1 }));
    }

    [Fact]
    public void Convert_UnsignedIntegerAndDateTime_AreKept()
    {
        var time = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);

        Assert.Equal(7UL, ClickHouseValues.Convert(7UL));
        Assert.Equal(time, ClickHouseValues.Convert(time));
    }

    [Fact]
    public void BuildConnectionString_DefaultsAndTls()
    {
        var profile = new ConnectionProfile(Guid.NewGuid(), "c", DatabaseDialect.MySql, "h", null, null, null, null, null);

        var plain = ClickHouseDatabaseConnection.BuildConnectionString(profile, "pw");
        var tls = ClickHouseDatabaseConnection.BuildConnectionString(profile with { Tls = TlsMode.Require, Port = 8443, Database = "d" }, "pw");

        Assert.Contains("Port=8123", plain, StringComparison.Ordinal);
        Assert.Contains("Database=default", plain, StringComparison.Ordinal);
        Assert.Contains("Protocol=http", plain, StringComparison.Ordinal);
        Assert.Contains("Protocol=https", tls, StringComparison.Ordinal);
        Assert.Contains("Port=8443", tls, StringComparison.Ordinal);
        Assert.Contains("Database=d", tls, StringComparison.Ordinal);
    }

    [Fact]
    public void BuildConnectionString_WithoutHost_Throws()
    {
        var profile = new ConnectionProfile(Guid.NewGuid(), "c", DatabaseDialect.MySql, null, null, null, null, null, null);

        Assert.Throws<ArgumentException>(() => ClickHouseDatabaseConnection.BuildConnectionString(profile, null));
    }
}
