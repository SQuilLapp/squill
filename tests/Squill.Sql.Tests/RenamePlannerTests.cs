using Squill.Core;
using Squill.Sql.Refactoring;
using Xunit;

namespace Squill.Sql.Tests;

public sealed class RenamePlannerTests
{
    private static ColumnDefinition Col(string name) => new(name, "int", true, false, null);

    private static readonly SchemaSnapshot Schema = new("public",
    [
        new TableInfo("public", "orders", TableKind.Table, [Col("id"), Col("total"), Col("customer_id")], [], []),
        new TableInfo("public", "customers", TableKind.Table, [Col("id"), Col("name")], [], []),
    ]);

    public static TheoryData<DatabaseDialect> Dialects() =>
        [DatabaseDialect.PostgreSql, DatabaseDialect.MySql, DatabaseDialect.SqlServer, DatabaseDialect.Sqlite, DatabaseDialect.Oracle, DatabaseDialect.Informix];

    /// <summary>Oracle folds a bare name to upper case, so its new names are given that way.</summary>
    private static string N(DatabaseDialect dialect, string name) => dialect == DatabaseDialect.Oracle ? name.ToUpperInvariant() : name;

    private static string Rename(string sql, DatabaseDialect dialect, RenameTarget target, string newName, SchemaSnapshot? schema = null)
        => RenamePlanner.Plan(sql, dialect, target, newName, schema ?? Schema).ApplyTo(sql);

    [Theory]
    [MemberData(nameof(Dialects))]
    public void Table_IsRenamedWithItsQualifiedSpelling_ButNotAnAliasWithTheSameName(DatabaseDialect dialect)
    {
        var target = RenameTarget.ForTable("public", "orders");
        Assert.Equal("select o.id from " + N(dialect, "purchases") + " o join public." + N(dialect, "purchases") + " p on 1 = 1 join customers orders on 1 = 1 where orders.id = 1",
            Rename("select o.id from orders o join public.orders p on 1 = 1 join customers orders on 1 = 1 where orders.id = 1", dialect, target, N(dialect, "purchases")));
    }

    [Theory]
    [MemberData(nameof(Dialects))]
    public void Column_OfAnotherTableWithTheSameName_IsLeftAlone(DatabaseDialect dialect)
    {
        var target = RenameTarget.ForColumn("public", "orders", "id");
        Assert.Equal("select o." + N(dialect, "ident") + ", c.id from orders o join customers c on c.id = o.customer_id where o." + N(dialect, "ident") + " = 1",
            Rename("select o.id, c.id from orders o join customers c on c.id = o.customer_id where o.id = 1", dialect, target, N(dialect, "ident")));
    }

    [Theory]
    [MemberData(nameof(Dialects))]
    public void StringsAndComments_AreUntouched(DatabaseDialect dialect)
    {
        var target = RenameTarget.ForTable("public", "orders");
        var plan = RenamePlanner.Plan("select 'orders' /* orders */ from orders -- orders\n", dialect, target, N(dialect, "sales"), Schema);
        Assert.Equal("select 'orders' /* orders */ from " + N(dialect, "sales") + " -- orders\n", plan.ApplyTo("select 'orders' /* orders */ from orders -- orders\n"));
        Assert.Empty(plan.Skipped);
    }

    [Fact]
    public void UnqualifiedColumn_IsEditedOnlyWhenItsSingleSourceIsTheTarget()
    {
        var target = RenameTarget.ForColumn("public", "orders", "total");
        Assert.Equal("select amount from orders", Rename("select total from orders", DatabaseDialect.PostgreSql, target, "amount"));

        var plan = RenamePlanner.Plan("select id from orders o join customers c on 1 = 1", DatabaseDialect.PostgreSql, RenameTarget.ForColumn("public", "orders", "id"), "key", Schema);
        Assert.Empty(plan.Edits);
        Assert.Single(plan.Skipped);
    }

    [Fact]
    public void UnqualifiedColumn_WithoutSchema_IsEditedWhenASingleTableIsVisible()
    {
        var target = RenameTarget.ForColumn(null, "orders", "total");
        var plan = RenamePlanner.Plan("select total from orders", DatabaseDialect.PostgreSql, target, "amount", null);
        Assert.Equal("select amount from orders", plan.ApplyTo("select total from orders"));
    }

    [Theory]
    [InlineData(DatabaseDialect.PostgreSql, "select \"Orders\".id from \"Orders\"", "select \"Sales\".id from \"Sales\"")]
    [InlineData(DatabaseDialect.MySql, "select `Orders`.id from `Orders`", "select `Sales`.id from `Sales`")]
    [InlineData(DatabaseDialect.SqlServer, "select [Orders].id from [Orders]", "select [Sales].id from [Sales]")]
    public void QuotedMixedCase_KeepsItsQuoting(DatabaseDialect dialect, string sql, string expected)
    {
        var schema = new SchemaSnapshot("public", [new TableInfo("public", "Orders", TableKind.Table, [Col("id")], [], [])]);
        Assert.Equal(expected, Rename(sql, dialect, RenameTarget.ForTable("public", "Orders"), "Sales", schema));
    }

    [Theory]
    [InlineData(DatabaseDialect.PostgreSql, "select * from sales", "select * from \"Sales\"")]
    [InlineData(DatabaseDialect.MySql, "select * from sales", "select * from `select`")]
    [InlineData(DatabaseDialect.SqlServer, "select * from sales", "select * from [my table]")]
    public void BareName_IsQuotedWhenTheNewNameNeedsIt(DatabaseDialect dialect, string sql, string expected)
    {
        var newName = expected.Contains("Sales", StringComparison.Ordinal) ? "Sales" : expected.Contains("select`", StringComparison.Ordinal) ? "select" : "my table";
        var schema = new SchemaSnapshot("public", [new TableInfo("public", "sales", TableKind.Table, [Col("id")], [], [])]);
        Assert.Equal(expected, Rename(sql, dialect, RenameTarget.ForTable("public", "sales"), newName, schema));
    }

    [Fact]
    public void CteColumnList_AndCteWithTheSameNameAsTheTable_AreNotTheTarget()
    {
        const string sql = "with orders(total) as (select 1) select total from orders";
        var plan = RenamePlanner.Plan(sql, DatabaseDialect.PostgreSql, RenameTarget.ForTable("public", "orders"), "sales", Schema);
        Assert.Empty(plan.Edits);
        plan = RenamePlanner.Plan(sql, DatabaseDialect.PostgreSql, RenameTarget.ForColumn("public", "orders", "total"), "amount", Schema);
        Assert.Empty(plan.Edits);
    }

    [Fact]
    public void JoinUsing_NeverEditsTheColumnOfAnAmbiguousSource()
    {
        const string sql = "select * from orders o join customers c using (id)";
        var plan = RenamePlanner.Plan(sql, DatabaseDialect.PostgreSql, RenameTarget.ForColumn("public", "orders", "id"), "ident", Schema);
        Assert.Equal(sql, plan.ApplyTo(sql));
        Assert.Single(plan.Skipped);
    }

    [Fact]
    public void TextThatDoesNotParse_OnlyGetsItsQualifiedNamesEdited()
    {
        const string sql = "select public.orders.id, orders.id from public.orders where (";
        var plan = RenamePlanner.Plan(sql, DatabaseDialect.PostgreSql, RenameTarget.ForTable("public", "orders"), "sales", Schema);
        Assert.Equal("select public.sales.id, orders.id from public.sales where (", plan.ApplyTo(sql));
        Assert.Equal(["unparsed"], plan.Skipped.Select(s => s.Reason));
    }

    [Fact]
    public void EmptyNewName_Throws() =>
        Assert.Throws<ArgumentException>(() => RenamePlanner.Plan("select 1", DatabaseDialect.PostgreSql, RenameTarget.ForTable(null, "t"), " ", null));
}
