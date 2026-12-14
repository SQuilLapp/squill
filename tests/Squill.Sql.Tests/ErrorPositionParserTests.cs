using Squill.Core;
using Squill.Sql.Analysis;
using Xunit;

namespace Squill.Sql.Tests;

public sealed class ErrorPositionParserTests
{
    [Theory]
    [InlineData(DatabaseDialect.PostgreSql, "SELECT * FORM t", "42601: syntax error at or near \"FORM\"\r\nPosition: 10", 9)]
    [InlineData(DatabaseDialect.PostgreSql, "SELECT 1", "no position here", 0)]
    [InlineData(DatabaseDialect.PostgreSql, "SELECT 1", "Position: 99", 0)]
    [InlineData(DatabaseDialect.MySql, "SELECT 1\nFROM\nWHERE x", "You have an error in your SQL syntax near 'WHERE' at line 3", 14)]
    [InlineData(DatabaseDialect.SqlServer, "SELECT 1\nFORM t", "Incorrect syntax near 't'. Line 2", 9)]
    [InlineData(DatabaseDialect.Sqlite, "SELECT * FORM t", "near \"FORM\": syntax error", 9)]
    [InlineData(DatabaseDialect.Sqlite, "SELECT 1", "near \"zz\": syntax error", 0)]
    [InlineData(DatabaseDialect.Oracle, "SELECT 1", "ORA-00900 Position: 3", 0)]
    public void Parse_ReadsThePositionOfTheDialect(DatabaseDialect dialect, string statement, string message, int expected) =>
        Assert.Equal(expected, ErrorPositionParser.Parse(dialect, statement, message));
}
