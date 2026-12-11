using Squill.Core;
using Squill.Presentation.Query;
using Xunit;

namespace Squill.Presentation.Tests.Query;

public sealed class ParameterScannerTests
{
    [Theory]
    [InlineData(DatabaseDialect.Sqlite, "SELECT :a, @b, $c, :a")]
    [InlineData(DatabaseDialect.SqlServer, "SELECT @a, @b, @c, @a")]
    [InlineData(DatabaseDialect.MySql, "SELECT @a, @b, @c, @a")]
    [InlineData(DatabaseDialect.PostgreSql, "SELECT @a, @b, @c, @a")]
    public void Scan_NamedParameters_ReturnsDistinctInOrder(DatabaseDialect dialect, string sql)
    {
        var names = ParameterScanner.Scan(sql, dialect);

        Assert.Equal(["a", "b", "c"], names);
    }

    [Fact]
    public void Scan_Informix_ReadsColonNamesAndLeavesBraceCommentsAlone()
    {
        Assert.Equal(["a", "b"], ParameterScanner.Scan("SELECT :a, :b, :a { :c }", DatabaseDialect.Informix));
        Assert.Equal("SELECT @a { :c }", ParameterScanner.Rewrite("SELECT :a { :c }", DatabaseDialect.Informix));
    }

    [Fact]
    public void Scan_ClickHouse_ReadsAtNamesAndTypedBraces()
    {
        const string sql = "SELECT @a, {b:UInt32}, {c : Array(String)}, @a, '@no', '{d:UInt8}' # @e\n, {'k': 1}";

        Assert.Equal(["a", "b", "c"], ParameterScanner.Scan(sql, DatabaseDialect.ClickHouse));
        Assert.False(ParameterScanner.HasPositional(sql, DatabaseDialect.ClickHouse));
        Assert.Equal("SELECT @a, @b, @c, @a, '@no', '{d:UInt8}' # @e\n, {'k': 1}", ParameterScanner.Rewrite(sql, DatabaseDialect.ClickHouse));
    }

    [Theory]
    [InlineData(DatabaseDialect.Sqlite, "SELECT ':a' -- :b\n, \":c\" /* :d */")]
    [InlineData(DatabaseDialect.SqlServer, "SELECT '@a' -- @b\n/* @d */")]
    [InlineData(DatabaseDialect.PostgreSql, "SELECT ':a', $$ :b $$ -- :c")]
    public void Scan_InsideStringsAndComments_IsIgnored(DatabaseDialect dialect, string sql)
    {
        Assert.Empty(ParameterScanner.Scan(sql, dialect));
        Assert.Equal(sql, ParameterScanner.Rewrite(sql, dialect));
    }

    [Fact]
    public void Scan_PostgresOperators_AreNotParameters()
    {
        Assert.Empty(ParameterScanner.Scan("SELECT a <@b, @-5, c @> d, @ x", DatabaseDialect.PostgreSql));
    }

    [Fact]
    public void Rewrite_ColonAndDollar_BecomeAt()
    {
        var sql = ParameterScanner.Rewrite("SELECT ':a', :a, $b -- :c", DatabaseDialect.Sqlite);

        Assert.Equal("SELECT ':a', @a, @b -- :c", sql);
    }

    [Theory]
    [InlineData(DatabaseDialect.Sqlite, "SELECT ?")]
    [InlineData(DatabaseDialect.Sqlite, "SELECT ?1")]
    [InlineData(DatabaseDialect.PostgreSql, "SELECT $1")]
    [InlineData(DatabaseDialect.MySql, "SELECT ?")]
    public void HasPositional_PositionalToken_ReturnsTrue(DatabaseDialect dialect, string sql)
    {
        Assert.True(ParameterScanner.HasPositional(sql, dialect));
        Assert.Empty(ParameterScanner.Scan(sql, dialect));
    }

    [Fact]
    public void HasPositional_NamedOnly_ReturnsFalse() =>
        Assert.False(ParameterScanner.HasPositional("SELECT :a", DatabaseDialect.Sqlite));

    [Fact]
    public void Variables_IgnoresCommentsAndKeepsStrings()
    {
        const string sql = "SELECT '${a}', ${b} /* ${c} */ -- ${d}\n, ${b}";

        Assert.Equal(["a", "b"], ParameterScanner.Variables(sql, DatabaseDialect.Sqlite));
    }

    [Fact]
    public void Substitute_ReplacesVariablesOnlyAndScanSkipsThem()
    {
        const string sql = "SELECT ${a}, :b /* ${a} */";
        var values = new Dictionary<string, ParameterValue> { ["${a}"] = new("${a}", "t.c", false) };

        Assert.Equal(["b"], ParameterScanner.Scan(sql, DatabaseDialect.Sqlite));
        Assert.Equal("SELECT t.c, :b /* ${a} */", ParameterScanner.Substitute(sql, DatabaseDialect.Sqlite, values));
    }
}
