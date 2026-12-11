using Squill.Core.Schema.CrossEngine;
using Xunit;

namespace Squill.Core.Tests.Schema;

public sealed class CrossEnginePairTests
{
    [Fact]
    public void For_ReturnsTheTwoSupportedPairs()
    {
        Assert.IsType<SqliteTypeMapper>(CrossEnginePair.For(DatabaseDialect.Sqlite, DatabaseDialect.PostgreSql)!.Source);
        Assert.IsType<MySqlTypeMapper>(CrossEnginePair.For(DatabaseDialect.MySql, DatabaseDialect.PostgreSql)!.Source);
        Assert.IsType<PostgresTypeMapper>(CrossEnginePair.For(DatabaseDialect.MySql, DatabaseDialect.PostgreSql)!.Target);
    }

    [Theory]
    [InlineData(DatabaseDialect.PostgreSql, DatabaseDialect.Sqlite)]
    [InlineData(DatabaseDialect.PostgreSql, DatabaseDialect.PostgreSql)]
    [InlineData(DatabaseDialect.SqlServer, DatabaseDialect.PostgreSql)]
    [InlineData(DatabaseDialect.MySql, DatabaseDialect.Sqlite)]
    public void For_ReturnsNullForAnyOtherCombination(DatabaseDialect source, DatabaseDialect target) =>
        Assert.Null(CrossEnginePair.For(source, target));
}
