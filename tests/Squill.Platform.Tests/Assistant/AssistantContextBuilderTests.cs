using Squill.Core;
using Squill.Platform.Assistant;
using Xunit;

namespace Squill.Platform.Tests.Assistant;

public sealed class AssistantContextBuilderTests
{
    private static ColumnDefinition Col(string n, bool pk = false) => new(n, "int", !pk, pk, null);

    private static TableInfo T(string name, params ForeignKeyInfo[] fks) =>
        new(null, name, TableKind.Table, [Col("id", true), Col("secretcol")], [], fks);

    private static ForeignKeyInfo Fk(string to) => new("fk", ["id"], null, to, ["id"]);

    private static SchemaSnapshot Schema() => new(null,
    [
        T("a"), T("b"), T("c"), T("orders", Fk("customers")), T("customers"), T("zzz", Fk("orders")),
    ]);

    private static AssistantContextInput Input(string sql = "select 1", string[]? refs = null,
        ConnectionEnvironment env = ConnectionEnvironment.None, bool redact = false,
        string[]? sampleCols = null, string?[][]? rows = null) =>
        new("explain", "PostgreSQL", "16", sql, refs ?? [], Schema(), env, redact, sampleCols, rows);

    private static string Text(AssistantPayloadPreview p) => p.Request.Messages[0].Content;

    [Fact]
    public void SelectsReferencedAndFkNeighboursThenByNameUpToCap()
    {
        var p = AssistantContextBuilder.Build(Input(refs: ["orders"]), new(MaxSchemaTables: 4));
        var text = Text(p);
        Assert.Contains("CREATE TABLE orders", text);
        Assert.Contains("CREATE TABLE customers", text);
        Assert.Contains("CREATE TABLE zzz", text);
        Assert.Contains("CREATE TABLE a ", text);
        Assert.DoesNotContain("CREATE TABLE b ", text);
        Assert.Contains("FOREIGN KEY (id) REFERENCES customers (id)", text);
    }

    [Fact]
    public void NoRowDataByDefault()
    {
        var input = Input(sampleCols: ["x"], rows: [["secret"]]);
        Assert.DoesNotContain("secret\n", Text(AssistantContextBuilder.Build(input, new(SendSampleRows: false))));
        Assert.DoesNotContain("Sample rows", Text(AssistantContextBuilder.Build(Input(rows: [["v"]]), new(SendSampleRows: true))));
    }

    [Fact]
    public void SampleRowsWithBothSwitchesAreCapped()
    {
        var rows = Enumerable.Range(0, 8).Select(i => new string?[] { i == 0 ? new string('x', 150) : "r" + i }).ToArray();
        var text = Text(AssistantContextBuilder.Build(Input(sampleCols: ["x"], rows: rows), new(SendSampleRows: true)));
        Assert.Contains(new string('x', 100) + "\n", text);
        Assert.DoesNotContain(new string('x', 101), text);
        Assert.Contains("r4", text);
        Assert.DoesNotContain("r5", text);
    }

    [Fact]
    public void RedactsLiteralsAndNeverCarriesConnectionData()
    {
        var text = Text(AssistantContextBuilder.Build(Input("select * from t where n = 'it''s' and m = 'x'", redact: true), new()));
        Assert.Contains("n = '?' and m = '?'", text);
        Assert.DoesNotContain("it''s", text);
        var plain = Text(AssistantContextBuilder.Build(Input("select 'x'"), new()));
        Assert.Contains("select 'x'", plain);
    }

    [Fact]
    public async Task PreviewIsExactlyWhatTheProviderReceivesAndProductionWarns()
    {
        var p = AssistantContextBuilder.Build(Input(env: ConnectionEnvironment.Production), new(BaseUrl: "http://localhost:11434/v1"));
        Assert.NotNull(p.Warning);
        Assert.Equal((p.Characters + 3) / 4, p.EstimatedTokens);
        Assert.Contains(Text(p), p.Text);
        var fake = new Fake();
        await p.ConfirmAndSend(fake, TestContext.Current.CancellationToken);
        Assert.Same(p.Request, fake.Received);
        Assert.Null(AssistantContextBuilder.Build(Input(), new()).Warning);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void Parts_CoverThePayloadExactly(bool withSql, bool withRows)
    {
        var history = new AssistantMessage[] { new("user", "first"), new("assistant", "second") };
        var input = Input(withSql ? "select 1" : "", refs: ["orders"], sampleCols: withRows ? ["id"] : null, rows: withRows ? [["1"], ["2"]] : null);
        var p = AssistantContextBuilder.Build(input, new(SendSampleRows: true), history);
        Assert.Equal(AssistantPayloadPartKind.System, p.Parts[0].Kind);
        Assert.Equal(p.Request.System, p.Parts[0].Text);
        Assert.Equal(["first", "second"], p.Parts.Where(x => x.Kind == AssistantPayloadPartKind.History).Select(x => x.Text));
        Assert.Equal([AssistantPayloadPartKind.System, AssistantPayloadPartKind.History, AssistantPayloadPartKind.History], p.Parts.Take(3).Select(x => x.Kind));
        var rest = p.Parts.Skip(3).ToList();
        Assert.Equal(string.Concat(rest.Select(x => x.Text)), p.Request.Messages[^1].Content);
        Assert.Equal(AssistantPayloadPartKind.Database, rest[0].Kind);
        Assert.Equal(AssistantPayloadPartKind.Request, rest[^1].Kind);
        Assert.Equal(withSql, rest.Any(x => x.Kind == AssistantPayloadPartKind.Sql));
        Assert.Equal(withRows, rest.Any(x => x.Kind == AssistantPayloadPartKind.SampleRows));
        Assert.Equal(withRows ? 2 : 0, rest.FirstOrDefault(x => x.Kind == AssistantPayloadPartKind.SampleRows)?.Count ?? 0);
        Assert.Equal(6, rest.Single(x => x.Kind == AssistantPayloadPartKind.Schema).Count);
    }

    [Fact]
    public void EffectiveBaseUrl_IsTheExplicitUrlOrTheProviderDefault()
    {
        Assert.Equal("https://api.openai.com/v1", new AssistantSettings().EffectiveBaseUrl);
        Assert.Equal("https://api.anthropic.com/v1", new AssistantSettings(Provider: AssistantProviderKind.Anthropic).EffectiveBaseUrl);
        Assert.Equal("http://localhost:1234/v1", new AssistantSettings(BaseUrl: "http://localhost:1234/v1").EffectiveBaseUrl);
        Assert.Equal("https://api.openai.com/v1", AssistantContextBuilder.Build(Input(), new()).BaseUrl);
    }

    private sealed class Fake : IAssistantProvider
    {
        public AssistantRequest? Received { get; private set; }

        public Task<AssistantReply> CompleteAsync(AssistantRequest request, CancellationToken ct)
        {
            Received = request;
            return Task.FromResult(new AssistantReply("ok", null, null));
        }
    }
}
