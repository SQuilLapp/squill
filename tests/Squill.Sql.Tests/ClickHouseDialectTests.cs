using Squill.Core;
using Squill.Sql.Completion;
using Squill.Sql.Ddl;
using Squill.Sql.Functions;
using Squill.Sql.Lexing;
using Squill.Sql.Statements;
using Squill.Sql.Syntax;
using Xunit;

namespace Squill.Sql.Tests;

public sealed class ClickHouseDialectTests
{
    private const DatabaseDialect ClickHouse = DatabaseDialect.ClickHouse;

    private static List<(TokenKind Kind, string Text)> Lex(string sql) =>
        [.. SqlTokenizers.For(ClickHouse).Tokenize(sql).Where(t => t.Kind != TokenKind.Whitespace).Select(t => (t.Kind, sql.Substring(t.Start, t.Length)))];

    [Theory]
    [InlineData("`my col`", TokenKind.QuotedIdentifier)]
    [InlineData("\"my col\"", TokenKind.QuotedIdentifier)]
    [InlineData("`a``b`", TokenKind.QuotedIdentifier)]
    [InlineData("\"a\\\"b\"", TokenKind.QuotedIdentifier)]
    [InlineData("'it\\'s'", TokenKind.StringLiteral)]
    [InlineData("'it''s'", TokenKind.StringLiteral)]
    [InlineData("{id:UInt32}", TokenKind.Parameter)]
    [InlineData("{ id : Array(String) }", TokenKind.Parameter)]
    [InlineData("{d:DateTime64(3, 'UTC')}", TokenKind.Parameter)]
    [InlineData("@name", TokenKind.Parameter)]
    [InlineData("# a comment", TokenKind.LineComment)]
    [InlineData("#! shebang", TokenKind.LineComment)]
    [InlineData("-- a comment", TokenKind.LineComment)]
    [InlineData("/* a /* nested */ still */", TokenKind.BlockComment)]
    public void Tokenizer_SingleToken_CoversAllText(string sql, TokenKind kind)
    {
        var token = Assert.Single(Lex(sql));
        Assert.Equal((kind, sql), token);
    }

    [Fact]
    public void Tokenizer_HashWithoutSpace_IsNotAComment() =>
        Assert.DoesNotContain(Lex("select 1 #c"), t => t.Kind == TokenKind.LineComment);

    [Fact]
    public void Tokenizer_MapLiteral_IsNotAParameter() =>
        Assert.DoesNotContain(Lex("select {'a': 1}"), t => t.Kind == TokenKind.Parameter);

    [Fact]
    public void Tokenizer_ParameterLookalikesInStringsAndComments_AreNotParameters() =>
        Assert.DoesNotContain(Lex("select '{id:UInt8}', '@x' -- {a:UInt8}\n# @b"), t => t.Kind == TokenKind.Parameter);

    [Fact]
    public void Tokenizer_CastOperator_IsOneToken() =>
        Assert.Contains((TokenKind.Operator, "::"), Lex("select a::UInt8"));

    [Theory]
    [InlineData("final")]
    [InlineData("sample")]
    [InlineData("prewhere")]
    [InlineData("settings")]
    [InlineData("format")]
    [InlineData("engine")]
    [InlineData("ttl")]
    [InlineData("array")]
    [InlineData("global")]
    [InlineData("optimize")]
    public void Tokenizer_ClickHouseWord_IsAKeyword(string word) =>
        Assert.Equal(TokenKind.Keyword, SqlTokenizers.For(ClickHouse).Tokenize(word)[0].Kind);

    private static string[] Split(string sql) =>
        [.. SqlStatementSplitter.Split(sql, ClickHouse).Select(s => sql.Substring(s.Start, s.Length))];

    [Fact]
    public void Split_SemicolonInsideStringsAndComments_DoesNotSplit()
    {
        const string Sql = "select 'a;b', 'c\\';d' -- x;y\n; select 2 /* ; */ # ;\n; select `a;b`";
        var pieces = Split(Sql);

        Assert.Equal(3, pieces.Length);
        Assert.StartsWith("select 'a;b'", pieces[0], StringComparison.Ordinal);
        Assert.StartsWith("select 2", pieces[1], StringComparison.Ordinal);
        Assert.Equal("select `a;b`", pieces[2]);
    }

    [Theory]
    [InlineData("orders", "orders")]
    [InlineData("Orders", "Orders")]
    [InlineData("first", "first")]
    [InlineData("final", "`final`")]
    [InlineData("my col", "`my col`")]
    [InlineData("a`b", "`a``b`")]
    public void Quote_KeepsCaseAndUsesBackticks(string name, string expected) =>
        Assert.Equal(expected, IdentifierQuoting.Quote(name, ClickHouse));

    [Fact]
    public void Functions_HaveTheClickHouseOnes() =>
        Assert.All(["uniq", "uniqExact", "quantile", "groupArray", "toDate", "toStartOfDay", "now", "multiIf", "arrayJoin", "JSONExtractString"],
            n => Assert.Contains(FunctionCatalog.For(ClickHouse), f => f.Name == n));

    [Fact]
    public void DataTypes_HaveTheClickHouseOnes() =>
        Assert.All(["UInt8", "UInt256", "Int128", "Float64", "Decimal(18, 2)", "FixedString(16)", "DateTime64(3)", "LowCardinality(String)", "Nullable(String)", "Array(String)", "Map(String, String)", "IPv6", "JSON"],
            t => Assert.Contains(t, DataTypeCatalog.For(ClickHouse)));

    [Fact]
    public void Keywords_OfAClauseStart_IncludeTheClickHouseStatements() =>
        Assert.Contains("OPTIMIZE", new KeywordCompletionProvider().GetCompletions(new SqlRequest("", 0, ClickHouse, new SchemaSnapshot("default", []))).Select(i => i.Label));

    [Fact]
    public void Diagnostics_SystemTables_AreNeverUnknown()
    {
        var request = new SqlRequest("select * from system.tables, information_schema.columns, system.numbers", 0, ClickHouse, new SchemaSnapshot("default", []));

        Assert.DoesNotContain(Analysis.SqlDiagnosticsProvider.GetDiagnostics(request), d => d.MessageCode == "sql.unknownTable");
    }

    [Fact]
    public void Diagnostics_UnknownTable_IsStillReported()
    {
        var request = new SqlRequest("select * from nowhere", 0, ClickHouse, new SchemaSnapshot("default", []));

        Assert.Contains(Analysis.SqlDiagnosticsProvider.GetDiagnostics(request), d => d.MessageCode == "sql.unknownTable");
    }

    [Fact]
    public void Parse_TypedParameterAndCast_HaveNoDiagnostic() =>
        Assert.Empty(SqlParser.Parse("select toUInt8(a)::UInt16 from t where id = {id:UInt32} and n > @n", ClickHouse).Diagnostics);

    [Theory]
    [InlineData("select id from customers final where id > 0")]
    [InlineData("select id from customers as c final prewhere id > 0 where id < 9")]
    [InlineData("select x from (select [1, 2] as a) left array join a as x, a as y")]
    [InlineData("select number from numbers(5) limit 1 by number, number % 2 limit 3")]
    [InlineData("select a from t limit 2 offset 1 by a")]
    [InlineData("select 1 settings max_threads = 1, max_block_size = 10 format JSON")]
    [InlineData("select [1, [2, 3][1]][2], (1, 'a').2, quantile(0.5)(x), quantiles(0.1, 0.9)(x)[1] from t")]
    [InlineData("with 3 as k, (select 1) as s, c as (select 2) select k from c")]
    public void Parse_ClickHouseConstructs_HaveNoDiagnostic(string sql) =>
        Assert.Empty(SqlParser.Parse(sql, ClickHouse).Diagnostics);

    [Fact]
    public void Parse_PrewhereAndWhere_AreOneCondition()
    {
        var select = Assert.IsType<SelectStatement>(Assert.Single(SqlParser.Parse("select 1 from t prewhere a = 1 where b = 2", ClickHouse).Statements));

        Assert.Equal("AND", Assert.IsType<BinaryExpr>(select.Where).Op);
    }

    [Theory]
    [InlineData("select [1, 2]")]
    [InlineData("select quantile(0.5)(x) from t")]
    public void Parse_ClickHouseOnlySyntax_StillFailsElsewhere(string sql) =>
        Assert.NotEmpty(SqlParser.Parse(sql, DatabaseDialect.PostgreSql).Diagnostics);
}
