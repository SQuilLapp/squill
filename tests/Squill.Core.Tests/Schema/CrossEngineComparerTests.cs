using Squill.Core.Schema.CrossEngine;
using Xunit;

namespace Squill.Core.Tests.Schema;

public sealed class CrossEngineComparerTests
{
    private static ColumnDefinition Col(string name, string type, bool nullable = true, bool pk = false, string? def = null, bool auto = false) =>
        new(name, type, nullable, pk, def, auto);

    private static TableInfo Table(string name, string? schema, ColumnDefinition[] cols, IndexInfo[]? idx = null, ForeignKeyInfo[]? fks = null) =>
        new(schema, name, TableKind.Table, cols, idx ?? [], fks ?? []);

    private static CrossEngineComparison Run(TableInfo[] source, TableInfo[] target) =>
        CrossEngineComparer.Compare(new SchemaSnapshot(null, source), new SchemaSnapshot("public", target), new CrossEngineNames());

    private static CrossEngineItem Find(CrossEngineComparison c, CrossEngineObject kind, string subject = "") =>
        c.Items.Single(i => i.Kind == kind && i.Subject == subject);

    [Fact]
    public void IdenticalSchemaIsEqual()
    {
        var s = Table("t", null, [Col("name", "TEXT")]);
        var t = Table("t", "public", [Col("name", "text")]);
        var c = Run([s], [t]);
        Assert.All(c.Items, i => Assert.Equal(CrossEngineVerdict.Equal, i.Verdict));
    }

    [Fact]
    public void IntegerPrimaryKeyIsEquivalentToBigintIdentity()
    {
        var s = Table("t", null, [Col("id", "INTEGER", false, true)]);
        var t = Table("t", "public", [Col("id", "bigint", false, true, auto: true)]);
        var c = Run([s], [t]);
        var col = Find(c, CrossEngineObject.Column, "id");
        Assert.Equal(CrossEngineVerdict.EquivalentUnderMapping, col.Verdict);
        Assert.Equal("INTEGER -> bigint", col.Mapping);
        Assert.Equal(CrossEngineVerdict.Equal, Find(c, CrossEngineObject.PrimaryKey).Verdict);
    }

    [Fact]
    public void SerialTargetIsEquivalentToo()
    {
        var s = Table("t", null, [Col("id", "INTEGER", false, true)]);
        var t = Table("t", "public", [Col("id", "bigserial", false, true)]);
        Assert.Equal(CrossEngineVerdict.EquivalentUnderMapping, Find(Run([s], [t]), CrossEngineObject.Column, "id").Verdict);
    }

    [Fact]
    public void NarrowerTargetTypeIsDifferent()
    {
        var s = Table("t", null, [Col("n", "INT")]);
        var t = Table("t", "public", [Col("n", "integer")]);
        var col = Find(Run([s], [t]), CrossEngineObject.Column, "n");
        Assert.Equal(CrossEngineVerdict.Different, col.Verdict);
        Assert.NotNull(col.Reason);
    }

    [Fact]
    public void IdentityAndNullabilityDifferencesAreReported()
    {
        var s = Table("t", null, [Col("id", "INTEGER", false, true), Col("a", "TEXT", false), Col("b", "TEXT")]);
        var t = Table("t", "public", [Col("id", "bigint", false, true), Col("a", "text"), Col("b", "text")]);
        var c = Run([s], [t]);
        Assert.Equal(CrossEngineVerdict.Different, Find(c, CrossEngineObject.Column, "id").Verdict);
        Assert.Equal(CrossEngineVerdict.Different, Find(c, CrossEngineObject.Column, "a").Verdict);
        Assert.Equal(CrossEngineVerdict.Equal, Find(c, CrossEngineObject.Column, "b").Verdict);
    }

    [Fact]
    public void DefaultsAreNormalizedAndWarnWhenDifferent()
    {
        var s = Table("t", null, [Col("a", "TEXT", def: "'x'"), Col("b", "TEXT", def: "'x'")]);
        var t = Table("t", "public", [Col("a", "text", def: "'x'::text"), Col("b", "text", def: "'y'::text")]);
        var c = Run([s], [t]);
        Assert.Null(Find(c, CrossEngineObject.Column, "a").Warnings);
        Assert.Single(Find(c, CrossEngineObject.Column, "b").Warnings!);
        Assert.Equal(CrossEngineVerdict.Equal, Find(c, CrossEngineObject.Column, "b").Verdict);
    }

    [Fact]
    public void OnlyInSourceAndOnlyInTarget()
    {
        var s = Table("a", null, [Col("x", "TEXT"), Col("y", "TEXT")]);
        var t = Table("a", "public", [Col("x", "text"), Col("z", "text")]);
        var extra = Table("b", "public", [Col("x", "text")]);
        var only = Table("c", null, [Col("x", "TEXT")]);
        var c = Run([s, only], [t, extra]);
        Assert.Equal(CrossEngineVerdict.OnlyInSource, Find(c, CrossEngineObject.Column, "y").Verdict);
        Assert.Equal(CrossEngineVerdict.OnlyInTarget, Find(c, CrossEngineObject.Column, "z").Verdict);
        Assert.Equal(CrossEngineVerdict.OnlyInSource, c.Items.Single(i => i.Kind == CrossEngineObject.Table && i.Table == "c").Verdict);
        Assert.Equal(CrossEngineVerdict.OnlyInTarget, c.Items.Single(i => i.Kind == CrossEngineObject.Table && i.Table == "b").Verdict);
    }

    [Fact]
    public void TablesInOtherSchemasAreIgnored()
    {
        var s = Table("t", null, [Col("x", "TEXT")]);
        var other = Table("t", "audit", [Col("x", "text")]);
        Assert.Equal(CrossEngineVerdict.OnlyInSource, Find(Run([s], [other]), CrossEngineObject.Table).Verdict);
    }

    [Fact]
    public void NameCaseDifferenceMatchesWithWarning()
    {
        var s = Table("Clients", null, [Col("Name", "TEXT")]);
        var t = Table("clients", "public", [Col("name", "text")]);
        var c = Run([s], [t]);
        Assert.Equal(CrossEngineVerdict.Equal, Find(c, CrossEngineObject.Table).Verdict);
        Assert.NotNull(Find(c, CrossEngineObject.Table).Warnings);
        Assert.NotNull(Find(c, CrossEngineObject.Column, "Name").Warnings);
    }

    [Fact]
    public void PrimaryKeyDifferenceIsReported()
    {
        var s = Table("t", null, [Col("a", "TEXT", false, true), Col("b", "TEXT")]);
        var t = Table("t", "public", [Col("a", "text", false), Col("b", "text", false, true)]);
        Assert.Equal(CrossEngineVerdict.Different, Find(Run([s], [t]), CrossEngineObject.PrimaryKey).Verdict);
    }

    [Fact]
    public void ForeignKeysIgnoreNamesAndCompareActions()
    {
        var cols = new[] { Col("p", "INTEGER") };
        var tcols = new[] { Col("p", "bigint") };
        ForeignKeyInfo Fk(string name, ReferentialAction del) => new(name, ["p"], null, "parent", ["id"], del);
        var c = Run([Table("t", null, cols, fks: [Fk("a", ReferentialAction.Cascade), new("x", ["q"], null, "parent", ["id"])])],
            [Table("t", "public", tcols, fks: [Fk("other", ReferentialAction.NoAction)])]);
        Assert.Equal(CrossEngineVerdict.Different, Find(c, CrossEngineObject.ForeignKey, "p->parent(id)").Verdict);
        Assert.Equal(CrossEngineVerdict.OnlyInSource, Find(c, CrossEngineObject.ForeignKey, "q->parent(id)").Verdict);

        var same = Run([Table("t", null, cols, fks: [Fk("a", ReferentialAction.Cascade)])], [Table("t", "public", tcols, fks: [Fk("z", ReferentialAction.Cascade)])]);
        Assert.Equal(CrossEngineVerdict.Equal, Find(same, CrossEngineObject.ForeignKey, "p->parent(id)").Verdict);
        var gone = Run([Table("t", null, cols)], [Table("t", "public", tcols, fks: [Fk("z", ReferentialAction.Cascade)])]);
        Assert.Equal(CrossEngineVerdict.OnlyInTarget, Find(gone, CrossEngineObject.ForeignKey, "p->parent(id)").Verdict);
    }

    [Fact]
    public void IndexesIgnoreNamesAndPrimaryKeyIndexes()
    {
        var s = Table("t", null, [Col("id", "INTEGER", false, true), Col("a", "TEXT"), Col("b", "TEXT")],
            [new("sqlite_autoindex_t_1", true, ["id"]), new("ix_a", false, ["a"]), new("ix_b", true, ["b"])]);
        var t = Table("t", "public", [Col("id", "bigint", false, true, auto: true), Col("a", "text"), Col("b", "text")],
            [new("t_pkey", true, ["id"]), new("idx_a_pg", false, ["a"]), new("ix_b", false, ["b"]), new("ix_c", false, ["a", "b"])]);
        var c = Run([s], [t]);
        Assert.Equal(CrossEngineVerdict.Equal, Find(c, CrossEngineObject.Index, "a").Verdict);
        Assert.Equal(CrossEngineVerdict.Different, Find(c, CrossEngineObject.Index, "b").Verdict);
        Assert.Equal(CrossEngineVerdict.OnlyInTarget, Find(c, CrossEngineObject.Index, "a,b").Verdict);
        Assert.DoesNotContain(c.Items, i => i.Kind == CrossEngineObject.Index && i.Subject == "id");
    }

    [Fact]
    public void MySqlToPostgres_MapsColumnsKeysAndReportsLosses()
    {
        var orders = Table("orders", "shop",
            [Col("id", "int unsigned", false, true, auto: true), Col("customer_id", "int unsigned", false), Col("paid", "tinyint(1)"), Col("mood", "enum('a','b')"), Col("at", "datetime(3)")],
            [new("orders_customer", false, ["customer_id"])],
            [new("fk_c", ["customer_id"], null, "customers", ["id"], ReferentialAction.Cascade)]);
        var target = Table("orders", "public",
            [Col("id", "bigint", false, true, auto: true), Col("customer_id", "bigint", false), Col("paid", "boolean"), Col("mood", "text"), Col("at", "timestamp")],
            [new("ix", false, ["customer_id"])],
            [new("fk", ["customer_id"], null, "customers", ["id"], ReferentialAction.Cascade)]);
        var c = CrossEngineComparer.Compare(new SchemaSnapshot("shop", [orders]), new SchemaSnapshot("public", [target]), new CrossEngineNames(), CrossEnginePair.For(DatabaseDialect.MySql, DatabaseDialect.PostgreSql)!);

        foreach (var col in new[] { "id", "customer_id", "paid", "mood", "at" })
            Assert.Equal(CrossEngineVerdict.EquivalentUnderMapping, Find(c, CrossEngineObject.Column, col).Verdict);
        Assert.Contains(Find(c, CrossEngineObject.Column, "mood").Warnings!, w => w.StartsWith("EnumAsText", StringComparison.Ordinal));
        Assert.Equal(CrossEngineVerdict.Equal, Find(c, CrossEngineObject.PrimaryKey).Verdict);
        Assert.Single(c.Items, i => i.Kind == CrossEngineObject.ForeignKey && i.Verdict == CrossEngineVerdict.Equal);
    }
}
