using Microsoft.Data.Sqlite;
using Squill.Core;
using Squill.Core.Data.Compare;
using Squill.Core.Schema.Compare;
using Squill.Data;
using Squill.Data.Sqlite;
using Squill.Presentation.Dump;
using Squill.Sql.Statements;
using Squill.Sql.Transactions;
using Xunit;

namespace Squill.Presentation.Tests.Dump;

public sealed class SchemaDumpWriterTests : IAsyncDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly string[] Source =
    [
        "create table parent (id integer primary key, name text not null)",
        "create table child (id integer primary key, parent_id integer references parent(id), note text, data blob)",
        "create index ix_child_note on child(note)",
        "create table a (id integer primary key, b_id integer references b(id))",
        "create table b (id integer primary key, a_id integer references a(id))",
        "create view v_child as select id, note from child",
        "insert into parent values (1, 'it''s'), (2, 'two')",
        "insert into child values (1, 1, null, x'00ff'), (2, 2, 'hello', null), (3, 1, 'multi' || char(10) || 'line', x'')",
    ];

    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"squill-dump-{Guid.NewGuid():N}");
    private readonly List<IAsyncDisposable> _open = [];

    public SchemaDumpWriterTests() => Directory.CreateDirectory(_dir);

    public async ValueTask DisposeAsync()
    {
        foreach (var d in _open)
            await d.DisposeAsync();
        SqliteConnection.ClearAllPools();
        Directory.Delete(_dir, true);
    }

    private sealed class SchemaOnlyConnection : IDatabaseConnection
    {
        public string ServerVersion => "16.1";

        public ValueTask<IResultReader> ExecuteAsync(string sql, IReadOnlyList<QueryParameter> parameters, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public ValueTask<SchemaSnapshot> ReadSchemaAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<IReadOnlyList<string>> ListDatabasesAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private async Task<IDatabaseConnection> OpenAsync(string name, params string[] sql)
    {
        var profile = new ConnectionProfile(Guid.NewGuid(), name, DatabaseDialect.Sqlite, null, null, null, null, Path.Combine(_dir, name + ".db"), null, ConnectionEnvironment.None);
        var c = await new SqliteDatabaseProvider().OpenAsync(profile, null, Ct);
        _open.Add(c);
        foreach (var s in sql)
            await RunAsync(c, s);
        return c;
    }

    private static async Task RunAsync(IDatabaseConnection c, string sql)
    {
        await using var r = await c.ExecuteAsync(sql, [], Ct);
        await r.ReadAllAsync(1000, Ct);
    }

    private static async IAsyncEnumerable<object?[]> RowsAsync(IDatabaseConnection c, string sql)
    {
        await using var r = await c.ExecuteAsync(sql, [], Ct);
        foreach (var row in await r.ReadAllAsync(10_000, Ct))
            yield return row;
    }

    private static TableInfo Table(string name, string fkName, string target) =>
        new("public", name, TableKind.Table, [new ColumnDefinition("id", "integer", false, true, null), new ColumnDefinition("o_id", "integer", true, false, null)], [],
            [new ForeignKeyInfo(fkName, ["o_id"], null, target, ["id"])]);

    [Fact]
    public async Task WriteAsync_SqliteDump_RestoresSameSchemaAndRows()
    {
        var source = await OpenAsync("source", Source);
        var schema = await source.ReadSchemaAsync(Ct);
        var path = Path.Combine(_dir, "dump.sql");
        var seen = new List<string>();

        await SchemaDumpWriter.WriteAsync(path, source, DatabaseDialect.Sqlite, schema, new DumpOptions { IncludeData = true }, new SyncProgress(seen), Ct);

        var target = await OpenAsync("target");
        var script = await File.ReadAllTextAsync(path, Ct);
        foreach (var span in SqlStatementSplitter.Split(script, DatabaseDialect.Sqlite))
        {
            var text = script.Substring(span.Start, span.Length);
            if (StatementClassifier.Classify(text, DatabaseDialect.Sqlite).Kind != StatementKind.Empty)
                try { await RunAsync(target, text); } catch (Exception e) { throw new InvalidOperationException(text, e); }
        }

        Assert.Empty(SchemaComparer.Compare(schema, await target.ReadSchemaAsync(Ct)).Differences);
        foreach (var (table, columns, compared) in new[] { ("parent", "id, name", new[] { 1 }), ("child", "id, parent_id, note, data", new[] { 1, 2, 3 }) })
        {
            var differences = await RowComparer.CompareAsync(
                RowsAsync(source, $"select {columns} from {table} order by id"), RowsAsync(target, $"select {columns} from {table} order by id"),
                [0], compared, new RowCompareSummary(), cancellationToken: Ct).ToListAsync(Ct);
            Assert.Empty(differences);
        }

        Assert.Equal(4, seen.Count);
        Assert.True(seen.IndexOf("parent") < seen.IndexOf("child"));
    }

    [Fact]
    public async Task WriteAsync_Cancelled_LeavesNoFile()
    {
        var source = await OpenAsync("source", Source);
        var schema = await source.ReadSchemaAsync(Ct);
        var path = Path.Combine(_dir, "dump.sql");
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            SchemaDumpWriter.WriteAsync(path, source, DatabaseDialect.Sqlite, schema, new DumpOptions { IncludeData = true }, null, cts.Token));

        Assert.Empty(Directory.GetFiles(_dir, "dump.sql*"));
    }

    [Fact]
    public async Task WriteAsync_ForeignKeyCycleOnPostgreSql_AddsConstraintAfterTables()
    {
        var schema = new SchemaSnapshot("public", [Table("a", "fk_a", "b"), Table("b", "fk_b", "a")]);
        var writer = new StringWriter();

        await SchemaDumpWriter.WriteAsync(writer, new SchemaOnlyConnection(), DatabaseDialect.PostgreSql, schema, new DumpOptions(), null, Ct);

        var text = writer.ToString();
        Assert.Contains("-- SQuilL dump of PostgreSql 16.1", text, StringComparison.Ordinal);
        Assert.Equal(1, text.Split("ALTER TABLE").Length - 1);
        Assert.True(text.IndexOf("ALTER TABLE", StringComparison.Ordinal) > text.LastIndexOf("CREATE TABLE", StringComparison.Ordinal));
    }

    [Fact]
    public async Task WriteAsync_ArrayColumnAndDrop_ListsSkippedColumnAndDropsFirst()
    {
        var t = new TableInfo("public", "t", TableKind.Table,
            [new ColumnDefinition("id", "integer", false, true, null), new ColumnDefinition("tags", "text[]", true, false, null)], [], []);
        var schema = new SchemaSnapshot("public", [t]);
        var writer = new StringWriter();

        await SchemaDumpWriter.WriteAsync(writer, new SchemaOnlyConnection(), DatabaseDialect.PostgreSql, schema, new DumpOptions { DropIfExists = true }, null, Ct);

        var text = writer.ToString();
        Assert.Contains("-- Skipped columns of t (generated or without a literal form): tags", text, StringComparison.Ordinal);
        Assert.True(text.IndexOf("DROP TABLE IF EXISTS", StringComparison.Ordinal) < text.IndexOf("CREATE TABLE", StringComparison.Ordinal));
    }

    [Fact]
    public async Task WriteAsync_MySql_WritesNamesOfTheDumpedDatabaseUnqualified()
    {
        TableInfo T(string name, ForeignKeyInfo[] fks) =>
            new("squill", name, TableKind.Table, [new ColumnDefinition("id", "int", false, true, null), new ColumnDefinition("o_id", "int", true, false, null)], [new IndexInfo("ix_" + name, false, ["o_id"])], fks);
        var schema = new SchemaSnapshot("squill",
        [
            T("sd_parent", []),
            T("sd_child", [new ForeignKeyInfo("fk_c", ["o_id"], "squill", "sd_parent", ["id"])]),
            T("cyc_a", [new ForeignKeyInfo("fk_a", ["o_id"], "squill", "cyc_b", ["id"])]),
            T("cyc_b", [new ForeignKeyInfo("fk_b", ["o_id"], "squill", "cyc_a", ["id"])]),
            T("far", [new ForeignKeyInfo("fk_far", ["o_id"], "other", "x", ["id"])]),
            new TableInfo("squill", "v", TableKind.View, [], [], [], Definition: "select 1"),
        ]);
        var writer = new StringWriter();

        await SchemaDumpWriter.WriteAsync(writer, new SchemaOnlyConnection(), DatabaseDialect.MySql, schema, new DumpOptions { DropIfExists = true }, null, Ct);

        var text = writer.ToString();
        Assert.Contains("CREATE TABLE `sd_parent`", text, StringComparison.Ordinal);
        Assert.Contains("REFERENCES `sd_parent`", text, StringComparison.Ordinal);
        Assert.Contains("DROP TABLE IF EXISTS `sd_parent`", text, StringComparison.Ordinal);
        Assert.Contains("DROP VIEW IF EXISTS `v`", text, StringComparison.Ordinal);
        Assert.Contains("CREATE VIEW `v`", text, StringComparison.Ordinal);
        Assert.Contains("ALTER TABLE `cyc_", text, StringComparison.Ordinal);
        Assert.Contains("REFERENCES `other`.`x`", text, StringComparison.Ordinal);
        Assert.DoesNotContain("`squill`.", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WriteAsync_MySql_StripsTheDumpedDatabaseFromViewBodies()
    {
        var body = "select `squill`.`sd_parent`.`id` AS `id`, `other`.`t`.`x` from `squill`.`sd_parent` where `squill`.`sd_parent`.`name` = 'squill.x'";
        var schema = new SchemaSnapshot("squill", [new TableInfo("squill", "v", TableKind.View, [], [], [], Definition: body)]);
        var writer = new StringWriter();

        await SchemaDumpWriter.WriteAsync(writer, new SchemaOnlyConnection(), DatabaseDialect.MySql, schema, new DumpOptions(), null, Ct);

        Assert.Contains("select `sd_parent`.`id` AS `id`, `other`.`t`.`x` from `sd_parent` where `sd_parent`.`name` = 'squill.x'", writer.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task WriteAsync_PostgreSql_StillQualifiesWithTheSchema()
    {
        var schema = new SchemaSnapshot("public", [Table("a", "fk_a", "b"), Table("b", "fk_b", "a")]);
        var writer = new StringWriter();

        await SchemaDumpWriter.WriteAsync(writer, new SchemaOnlyConnection(), DatabaseDialect.PostgreSql, schema, new DumpOptions(), null, Ct);

        Assert.Contains("\"public\".", writer.ToString(), StringComparison.Ordinal);
    }

    private sealed class SyncProgress(List<string> sink) : IProgress<string>
    {
        public void Report(string value) => sink.Add(value);
    }
}
