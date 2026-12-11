namespace Squill.Core.Schema.CrossEngine;

/// <summary>Compares a SQLite schema with a PostgreSQL schema through the neutral type model (tables, columns, primary and foreign keys, indexes).</summary>
public static class CrossEngineComparer
{
    /// <summary>Compares the two snapshots; names are matched case-insensitively and a case difference is reported as a warning.</summary>
    /// <param name="source">The SQLite snapshot.</param>
    /// <param name="target">The PostgreSQL snapshot.</param>
    /// <param name="names">Identifier mapping; its target schema is the PostgreSQL schema the SQLite tables are compared with.</param>
    /// <returns>One item per compared object.</returns>
    public static CrossEngineComparison Compare(SchemaSnapshot source, SchemaSnapshot target, CrossEngineNames names) =>
        Compare(source, target, names, CrossEnginePair.SqliteToPostgres);

    /// <summary>Compares the two snapshots with the type mappers of <paramref name="pair"/>.</summary>
    /// <param name="source">The source snapshot.</param>
    /// <param name="target">The PostgreSQL snapshot.</param>
    /// <param name="names">Identifier mapping.</param>
    /// <param name="pair">The mappers of the two engines.</param>
    /// <returns>One item per compared object.</returns>
    public static CrossEngineComparison Compare(SchemaSnapshot source, SchemaSnapshot target, CrossEngineNames names, CrossEnginePair pair)
    {
        var items = new List<CrossEngineItem>();
        var targetTables = target.Tables
            .Where(t => t.Kind == TableKind.Table && (t.Schema is null || string.Equals(t.Schema, names.TargetSchema, StringComparison.OrdinalIgnoreCase)))
            .ToList();
        var sourceTables = source.Tables.Where(t => t.Kind == TableKind.Table).ToList();

        foreach (var s in sourceTables.OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase))
        {
            var t = targetTables.FirstOrDefault(x => Same(x.Name, s.Name));
            if (t is null)
            {
                items.Add(new(CrossEngineObject.Table, s.Name, "", CrossEngineVerdict.OnlyInSource));
                continue;
            }
            items.Add(new(CrossEngineObject.Table, s.Name, "", CrossEngineVerdict.Equal, Warnings: CaseWarning(s.Name, t.Name)));
            CompareColumns(s, t, items, pair);
            ComparePrimaryKey(s, t, items);
            CompareForeignKeys(s, t, items);
            CompareIndexes(s, t, items);
        }

        foreach (var t in targetTables.Where(t => !sourceTables.Any(s => Same(s.Name, t.Name))).OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase))
            items.Add(new(CrossEngineObject.Table, t.Name, "", CrossEngineVerdict.OnlyInTarget));

        return new CrossEngineComparison(items);
    }

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static string[]? CaseWarning(string a, string b) => a == b ? null : [$"name case differs: {a} / {b}"];

    private static void CompareColumns(TableInfo s, TableInfo t, List<CrossEngineItem> items, CrossEnginePair pair)
    {
        var singlePk = s.Columns.Count(c => c.IsPrimaryKey) == 1;
        foreach (var sc in s.Columns)
        {
            var tc = t.Columns.FirstOrDefault(c => Same(c.Name, sc.Name));
            items.Add(tc is null
                ? new(CrossEngineObject.Column, s.Name, sc.Name, CrossEngineVerdict.OnlyInSource)
                : CompareColumn(s.Name, sc, tc, singlePk && sc.IsPrimaryKey, pair));
        }
        foreach (var tc in t.Columns.Where(c => !s.Columns.Any(sc => Same(sc.Name, c.Name))))
            items.Add(new(CrossEngineObject.Column, s.Name, tc.Name, CrossEngineVerdict.OnlyInTarget));
    }

    private static CrossEngineItem CompareColumn(string table, ColumnDefinition sc, ColumnDefinition tc, bool singlePk, CrossEnginePair pair)
    {
        var warnings = new List<string>(CaseWarning(sc.Name, tc.Name) ?? []);
        var (srcType, srcLoss) = pair.Source.ToNeutral(sc.DataType, singlePk);
        var (tgtType, _) = pair.Target.ToNeutral(tc.DataType);
        if (srcLoss is not null) warnings.Add($"{srcLoss.Kind}: {srcLoss.TypeText}");

        var srcAuto = srcType.IsAutoIncrement || sc.IsAutoIncrement;
        var tgtAuto = tgtType.IsAutoIncrement || tc.IsAutoIncrement;
        var (expected, expectedLoss) = pair.Target.FromNeutral(srcType with { IsAutoIncrement = false });
        if (expectedLoss is not null) warnings.Add($"{expectedLoss.Kind}: {expectedLoss.TypeText}");
        var expectedNeutral = pair.Target.ToNeutral(expected).Type;

        string? reason = null;
        if (tgtType with { IsAutoIncrement = false } != expectedNeutral)
            reason = $"type {sc.DataType} maps to {expected}, target is {tc.DataType}";
        else if (srcAuto != tgtAuto)
            reason = srcAuto ? "identity on the source only" : "identity on the target only";
        else if (!sc.IsPrimaryKey && !tc.IsPrimaryKey && sc.IsNullable != tc.IsNullable)
            reason = sc.IsNullable ? "nullable in the source, NOT NULL in the target" : "NOT NULL in the source, nullable in the target";

        if (reason is null && !srcAuto && NormalizeDefault(sc.DefaultExpression) != NormalizeDefault(tc.DefaultExpression))
            warnings.Add($"default differs: {sc.DefaultExpression ?? "(none)"} / {tc.DefaultExpression ?? "(none)"}");

        IReadOnlyList<string>? w = warnings.Count == 0 ? null : warnings;
        if (reason is not null)
            return new(CrossEngineObject.Column, table, sc.Name, CrossEngineVerdict.Different, Reason: reason, Warnings: w);
        var same = string.Equals(sc.DataType, tc.DataType, StringComparison.OrdinalIgnoreCase) && !srcAuto;
        return same
            ? new(CrossEngineObject.Column, table, sc.Name, CrossEngineVerdict.Equal, Warnings: w)
            : new(CrossEngineObject.Column, table, sc.Name, CrossEngineVerdict.EquivalentUnderMapping, Mapping: $"{sc.DataType} -> {tc.DataType}", Warnings: w);
    }

    // shortcut: strips outer parentheses and ::casts only; richer expressions compare as text, upgrade with real default parsing.
    private static string NormalizeDefault(string? d)
    {
        if (string.IsNullOrWhiteSpace(d)) return "";
        d = d.Trim();
        while (d.Length > 1 && d[0] == '(' && d[^1] == ')') d = d[1..^1].Trim();
        var cast = d.IndexOf("::", StringComparison.Ordinal);
        if (cast > 0) d = d[..cast];
        return d.Trim().ToLowerInvariant();
    }

    private static string[] PkColumns(TableInfo t) => [.. t.Columns.Where(c => c.IsPrimaryKey).Select(c => c.Name.ToLowerInvariant())];

    private static void ComparePrimaryKey(TableInfo s, TableInfo t, List<CrossEngineItem> items)
    {
        var sp = PkColumns(s);
        var tp = PkColumns(t);
        if (sp.Length == 0 && tp.Length == 0) return;
        var verdict = sp.Length == 0 ? CrossEngineVerdict.OnlyInTarget
            : tp.Length == 0 ? CrossEngineVerdict.OnlyInSource
            : sp.SequenceEqual(tp) ? CrossEngineVerdict.Equal : CrossEngineVerdict.Different;
        items.Add(new(CrossEngineObject.PrimaryKey, s.Name, "", verdict,
            Reason: verdict == CrossEngineVerdict.Different ? $"({string.Join(", ", sp)}) / ({string.Join(", ", tp)})" : null));
    }

    private static string FkKey(ForeignKeyInfo f) =>
        $"{string.Join(",", f.Columns).ToLowerInvariant()}->{f.ReferencedTable.ToLowerInvariant()}({string.Join(",", f.ReferencedColumns).ToLowerInvariant()})";

    private static void CompareForeignKeys(TableInfo s, TableInfo t, List<CrossEngineItem> items)
    {
        foreach (var sf in s.ForeignKeys)
        {
            var key = FkKey(sf);
            var tf = t.ForeignKeys.FirstOrDefault(f => FkKey(f) == key);
            if (tf is null)
                items.Add(new(CrossEngineObject.ForeignKey, s.Name, key, CrossEngineVerdict.OnlyInSource));
            else if (sf.OnDelete != tf.OnDelete || sf.OnUpdate != tf.OnUpdate)
                items.Add(new(CrossEngineObject.ForeignKey, s.Name, key, CrossEngineVerdict.Different,
                    Reason: $"ON DELETE {sf.OnDelete}/{tf.OnDelete}, ON UPDATE {sf.OnUpdate}/{tf.OnUpdate}"));
            else
                items.Add(new(CrossEngineObject.ForeignKey, s.Name, key, CrossEngineVerdict.Equal));
        }
        foreach (var tf in t.ForeignKeys.Where(f => !s.ForeignKeys.Any(sf => FkKey(sf) == FkKey(f))))
            items.Add(new(CrossEngineObject.ForeignKey, s.Name, FkKey(tf), CrossEngineVerdict.OnlyInTarget));
    }

    private static string ColsKey(IndexInfo i) => string.Join(",", i.Columns).ToLowerInvariant();

    private static void CompareIndexes(TableInfo s, TableInfo t, List<CrossEngineItem> items)
    {
        // The primary-key index exists on both sides under engine-specific names and is covered by the key comparison.
        var si = s.Indexes.Where(i => !IsPkIndex(i, s)).ToList();
        var ti = t.Indexes.Where(i => !IsPkIndex(i, t)).ToList();
        foreach (var x in si)
        {
            var y = ti.FirstOrDefault(i => ColsKey(i) == ColsKey(x));
            var subject = ColsKey(x);
            items.Add(y is null ? new(CrossEngineObject.Index, s.Name, subject, CrossEngineVerdict.OnlyInSource)
                : x.IsUnique != y.IsUnique ? new(CrossEngineObject.Index, s.Name, subject, CrossEngineVerdict.Different, Reason: x.IsUnique ? "unique in the source only" : "unique in the target only")
                : new(CrossEngineObject.Index, s.Name, subject, CrossEngineVerdict.Equal));
        }
        foreach (var y in ti.Where(y => !si.Any(x => ColsKey(x) == ColsKey(y))))
            items.Add(new(CrossEngineObject.Index, s.Name, ColsKey(y), CrossEngineVerdict.OnlyInTarget));
    }

    private static bool IsPkIndex(IndexInfo i, TableInfo t) => i.IsUnique && ColsKey(i) == string.Join(",", PkColumns(t));
}
