using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Squill.Core;
using Squill.Core.Design;
using Squill.Core.Schema.CrossEngine;
using Squill.Sql.Ddl;

namespace Squill.Sql.Migration;

/// <summary>Inputs of <see cref="CrossEngineScriptBuilder"/> that are not schema data.</summary>
/// <param name="SourceName">Display name of the SQLite connection, written in the header comment.</param>
/// <param name="TargetName">Display name of the PostgreSQL connection, written in the header comment.</param>
/// <param name="GeneratedAt">Local date and time written in the header comment; the builder never reads the clock.</param>
public sealed record CrossEngineScriptOptions(string SourceName, string TargetName, DateTime GeneratedAt)
{
    /// <summary>Whether tables, columns, keys and indexes that exist only in the target are dropped; off by default.</summary>
    public bool DropExtraObjects { get; init; }

    /// <summary>Whether the statements are wrapped in a transaction (PostgreSQL DDL is transactional).</summary>
    public bool WrapInTransaction { get; init; } = true;
}

/// <summary>
/// Turns a <see cref="CrossEngineComparison"/> of a SQLite or MySQL source and a PostgreSQL target into the PostgreSQL script that makes the target match
/// the source. Shortcuts: default expressions are copied as written (a SQLite boolean default of <c>0</c> is rejected by PostgreSQL; MySQL has a few rewrites), an identity
/// difference on an existing column is not scripted, and a table whose column mapping is not accepted is skipped whole.
/// </summary>
public static partial class CrossEngineScriptBuilder
{
    private const DatabaseDialect Pg = DatabaseDialect.PostgreSql;

    /// <summary>Builds the script of a SQLite source.</summary>
    /// <param name="source">The SQLite snapshot.</param>
    /// <param name="target">The PostgreSQL snapshot.</param>
    /// <param name="names">Identifier mapping; its target schema receives the tables.</param>
    /// <param name="comparison">The result of <see cref="CrossEngineComparer.Compare(SchemaSnapshot, SchemaSnapshot, CrossEngineNames)"/> on the same snapshots.</param>
    /// <param name="acceptedLosses">Type texts of the lossy mappings the user accepted (<see cref="Loss.TypeText"/> or the source column type); a column with another lossy mapping is left out with a comment.</param>
    /// <param name="options">Header names, clock, transaction choice and the drop option.</param>
    /// <returns>The script; <see cref="MigrationScript.ChangeCount"/> counts the objects it creates, changes or drops.</returns>
    public static MigrationScript Build(
        SchemaSnapshot source,
        SchemaSnapshot target,
        CrossEngineNames names,
        CrossEngineComparison comparison,
        IReadOnlySet<string> acceptedLosses,
        CrossEngineScriptOptions options) =>
        Build(source, target, names, comparison, acceptedLosses, options, CrossEnginePair.For(DatabaseDialect.Sqlite, DatabaseDialect.PostgreSql)!);

    /// <summary>Builds the script for the given engine pair.</summary>
    /// <param name="source">The source snapshot.</param>
    /// <param name="target">The PostgreSQL snapshot.</param>
    /// <param name="names">Identifier mapping; its target schema receives the tables.</param>
    /// <param name="comparison">The result of the comparer on the same snapshots and pair.</param>
    /// <param name="acceptedLosses">Type texts of the lossy mappings the user accepted.</param>
    /// <param name="options">Header names, clock, transaction choice and the drop option.</param>
    /// <param name="pair">The source and target type mappers; the target must be PostgreSQL.</param>
    /// <returns>The script.</returns>
    public static MigrationScript Build(
        SchemaSnapshot source,
        SchemaSnapshot target,
        CrossEngineNames names,
        CrossEngineComparison comparison,
        IReadOnlySet<string> acceptedLosses,
        CrossEngineScriptOptions options,
        CrossEnginePair pair)
    {
        ArgumentNullException.ThrowIfNull(pair);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(names);
        ArgumentNullException.ThrowIfNull(comparison);
        ArgumentNullException.ThrowIfNull(acceptedLosses);
        ArgumentNullException.ThrowIfNull(options);
        return new Run(source, target, names, comparison, new HashSet<string>(acceptedLosses, StringComparer.OrdinalIgnoreCase), options, pair).Build();
    }

    private sealed partial class Run(
        SchemaSnapshot source, SchemaSnapshot target, CrossEngineNames names, CrossEngineComparison comparison, HashSet<string> accepted, CrossEngineScriptOptions options, CrossEnginePair pair)
    {
        private readonly IDdlGenerator _ddl = DdlGenerators.For(Pg);
        private readonly List<string> _drops = [], _creates = [], _alters = [], _comments = [];
        private readonly List<MigrationNote> _notes = [];
        private readonly List<TableInfo> _targetTables = [.. target.Tables.Where(t => t.Kind == TableKind.Table
            && (t.Schema is null || string.Equals(t.Schema, names.TargetSchema, StringComparison.OrdinalIgnoreCase)))];
        private readonly HashSet<string> _indexNames = new(target.Tables.SelectMany(t => t.Indexes).Select(i => i.Name), StringComparer.OrdinalIgnoreCase);
        private int _changes;

        public MigrationScript Build()
        {
            var sourceTables = source.Tables.Where(t => t.Kind == TableKind.Table).ToList();
            var created = new List<TableInfo>();
            foreach (var group in comparison.Items.GroupBy(i => i.Table, StringComparer.OrdinalIgnoreCase))
            {
                var s = sourceTables.FirstOrDefault(t => Same(t.Name, group.Key));
                var t = _targetTables.FirstOrDefault(x => Same(x.Name, group.Key));
                var tableItem = group.First(i => i.Kind == CrossEngineObject.Table);
                if (tableItem.Verdict == CrossEngineVerdict.OnlyInSource && s is not null)
                    created.Add(s);
                else if (s is not null && t is not null)
                    AlterTable(s, t, [.. group]);
            }

            CreateTables(created);
            if (options.DropExtraObjects)
                DropTables(comparison.Items.Where(i => i is { Kind: CrossEngineObject.Table, Verdict: CrossEngineVerdict.OnlyInTarget }));
            return Assemble();
        }

        private MigrationScript Assemble()
        {
            var blocks = new List<string>
            {
                $"-- {options.SourceName} -> {options.TargetName} . generated {options.GeneratedAt.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)}",
            };
            blocks.AddRange(_comments);
            var body = new List<string>([.. _drops, .. _creates, .. _alters]);
            if (body.Count == 0)
            {
                blocks.Add("-- no change needed");
                return new(string.Join("\n\n", blocks), 0, [.. _notes.Distinct()]);
            }

            if (options.WrapInTransaction)
                blocks.Add("BEGIN;");
            blocks.AddRange(body);
            if (options.WrapInTransaction)
                blocks.Add("COMMIT;");
            return new(string.Join("\n\n", blocks), _changes, [.. _notes.Distinct()]);
        }

        private static bool Same(string? a, string? b) => string.Equals(a ?? "", b ?? "", StringComparison.OrdinalIgnoreCase);

        private static void Emit(List<string> to, IEnumerable<string> statements)
        {
            var list = statements.ToList();
            if (list.Count > 0)
                to.Add(DdlGenerators.ToScript(list));
        }

        private void Comment(string text) => _comments.Add($"-- {text}");

        // The PostgreSQL column of a SQLite one; null (and a comment) when its mapping is lossy and not accepted.
        private ColumnDesign? MapColumn(string table, ColumnDefinition c, bool singlePk, bool original)
        {
            var (neutral, l1) = pair.Source.ToNeutral(c.DataType, singlePk);
            var auto = neutral.IsAutoIncrement || c.IsAutoIncrement;
            var (text, l2) = pair.Target.FromNeutral(neutral with { IsAutoIncrement = false });
            var loss = l1 ?? l2;
            if (loss is not null && !accepted.Contains(loss.TypeText) && !accepted.Contains(c.DataType))
            {
                Comment($"left out {table}.{c.Name}: the mapping of {c.DataType} to {text} ({loss.Kind}) is not accepted");
                return null;
            }

            return new ColumnDesign(original ? c.Name : null, c.Name, text, c.IsNullable && !c.IsPrimaryKey, auto ? null : Default(table, c, neutral), auto);
        }

        // shortcut: only the MySQL defaults that PostgreSQL rejects are rewritten; any other default is copied, upgrade when a real default fails.
        private string? Default(string table, ColumnDefinition c, NeutralType neutral)
        {
            var d = c.DefaultExpression;
            if (d is null || pair.Source.Dialect != DatabaseDialect.MySql)
                return d;
            var onUpdate = OnUpdate().Match(d);
            if (onUpdate.Success)
            {
                Comment($"{table}.{c.Name}: ON UPDATE {onUpdate.Groups[1].Value} dropped, PostgreSQL has no column equivalent");
                d = d[..onUpdate.Index].Trim();
            }

            if (neutral.Family == NeutralFamily.Boolean)
                return d.Trim('\'') switch { "0" => "false", "1" => "true", _ => d };
            return Now().IsMatch(d) ? "CURRENT_TIMESTAMP" : d;
        }

        [GeneratedRegex(@"\s+on\s+update\s+(.+)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex OnUpdate();

        [GeneratedRegex(@"^(current_timestamp|now)\s*(\(\s*\d*\s*\))?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex Now();

        // PostgreSQL index names are unique per schema (MySQL: per table): a clash takes the <table>_<index> form, cut to 63 bytes and numbered until free.
        private string UniqueIndexName(string table, string name)
        {
            name = Cut(name, 63);
            if (_indexNames.Add(name))
                return name;
            var baseName = $"{table}_{name}";
            var candidate = Cut(baseName, 63);
            for (var n = 2; !_indexNames.Add(candidate); n++)
                candidate = Cut(baseName, 63 - $"_{n}".Length) + $"_{n}";
            Comment($"index {name} renamed to {candidate}: index names are unique per schema in PostgreSQL");
            return candidate;
        }

        private static string Cut(string text, int maxBytes)
        {
            while (Encoding.UTF8.GetByteCount(text) > maxBytes)
                text = text[..^1];
            return text;
        }

        private static string[] PkColumns(TableInfo t) => [.. t.Columns.Where(c => c.IsPrimaryKey).Select(c => c.Name)];

        private static string Join(IEnumerable<string> names) => string.Join(",", names).ToLowerInvariant();

        private static string KeyOf(IEnumerable<string> columns, string table, IEnumerable<string> referenced) =>
            $"{Join(columns)}->{table.ToLowerInvariant()}({Join(referenced)})";

        private static string FkKey(ForeignKeyInfo f) => KeyOf(f.Columns, f.ReferencedTable, f.ReferencedColumns);

        private static string Generated(string prefix, string table, IEnumerable<string> columns) =>
            $"{prefix}_{table}_{string.Join("_", columns)}".ToLowerInvariant();

        private ForeignKeyDesign Fk(TableInfo s, ForeignKeyInfo f, string? original) => new(original,
            string.IsNullOrEmpty(f.Name) ? Generated("fk", s.Name, f.Columns) : f.Name,
            f.Columns, names.TargetSchema, f.ReferencedTable, f.ReferencedColumns, f.OnDelete, f.OnUpdate);

        private IndexDesign Index(TableInfo s, IndexInfo i) => new(null,
            UniqueIndexName(s.Name, (pair.Source.Dialect == DatabaseDialect.Sqlite && i.Name.StartsWith("sqlite_autoindex", StringComparison.OrdinalIgnoreCase)) || string.IsNullOrEmpty(i.Name)
                ? Generated(i.IsUnique ? "ux" : "ix", s.Name, i.Columns) : i.Name),
            i.IsUnique, i.Columns);

        // The unique index over exactly the primary key duplicates the key itself.
        private static bool IsPkIndex(IndexInfo i, TableInfo t) => i.IsUnique && Join(i.Columns) == Join(PkColumns(t));

        private void CreateTables(List<TableInfo> tables)
        {
            var designs = new List<(TableInfo Table, TableDesign Design)>();
            foreach (var s in tables)
            {
                var singlePk = s.Columns.Count(c => c.IsPrimaryKey) == 1;
                var columns = s.Columns.Select(c => MapColumn(s.Name, c, singlePk && c.IsPrimaryKey, false)).ToList();
                if (columns.Contains(null))
                {
                    Comment($"left out table {s.Name}");
                    continue;
                }

                designs.Add((s, new TableDesign(names.TargetSchema, s.Name, [.. columns.OfType<ColumnDesign>()], PkColumns(s), null,
                    [.. s.Indexes.Where(i => !IsPkIndex(i, s)).Select(i => Index(s, i))],
                    [.. s.ForeignKeys.Select(f => Fk(s, f, null))])));
            }

            // Referenced tables first; a loop is broken by adding the foreign keys of the first table afterwards.
            var remaining = designs.Select(d => d.Design).ToList();
            var emitted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool Existing(string table) => _targetTables.Any(t => Same(t.Name, table));
            bool Pending(TableDesign d, ForeignKeyDesign f) => !Same(f.ReferencedTable, d.Name) && remaining.Any(o => Same(o.Name, f.ReferencedTable));
            var deferred = new List<string>();
            while (remaining.Count > 0)
            {
                var next = remaining.FirstOrDefault(d => !d.ForeignKeys.Any(f => Pending(d, f))) ?? remaining[0];
                remaining.Remove(next);
                var kept = new List<ForeignKeyDesign>();
                foreach (var f in next.ForeignKeys)
                {
                    if (Pending(next, f))
                        deferred.Add($"ALTER TABLE {SqlQuoting.QualifiedName(next.Schema, next.Name, Pg)} ADD {DdlWriter.ForeignKey(f, Pg)}");
                    else if (Same(f.ReferencedTable, next.Name) || emitted.Contains(f.ReferencedTable) || Existing(f.ReferencedTable))
                        kept.Add(f);
                    else
                        Comment($"left out foreign key {f.Name} of {next.Name}: {f.ReferencedTable} is not created");
                }

                emitted.Add(next.Name);
                Emit(_creates, _ddl.CreateTable(next with { ForeignKeys = kept }));
                _changes++;
            }

            foreach (var sql in deferred)
                Emit(_creates, [sql]);
        }

        private void DropTables(IEnumerable<CrossEngineItem> items)
        {
            var doomed = items.Select(i => _targetTables.First(t => Same(t.Name, i.Table))).ToList();
            foreach (var t in TableDropPlan.Build(doomed, target).Order)
            {
                Emit(_drops, _ddl.DropTable(t.Schema ?? names.TargetSchema, t.Name));
                _notes.Add(new(MigrationNoteKind.DropsData, t.Name));
                _changes++;
            }
        }

        private void AlterTable(TableInfo s, TableInfo t, List<CrossEngineItem> items)
        {
            var original = TableDesign.FromTable(t) with { Schema = t.Schema ?? names.TargetSchema };
            var columns = original.Columns.ToList();
            var pk = original.PrimaryKey.ToList();
            var indexes = original.Indexes.ToList();
            var fks = original.ForeignKeys.ToList();
            var singlePk = s.Columns.Count(c => c.IsPrimaryKey) == 1;
            string TargetName(string sourceColumn) => t.Columns.FirstOrDefault(c => Same(c.Name, sourceColumn))?.Name ?? sourceColumn;
            var changes = 0;

            foreach (var item in items)
            {
                switch (item.Kind, item.Verdict)
                {
                    case (CrossEngineObject.Column, CrossEngineVerdict.OnlyInSource):
                        if (MapColumn(s.Name, s.Columns.First(c => Same(c.Name, item.Subject)), false, false) is { } add)
                        {
                            columns.Add(add);
                            changes++;
                        }

                        break;
                    case (CrossEngineObject.Column, CrossEngineVerdict.Different):
                        var sc = s.Columns.First(c => Same(c.Name, item.Subject));
                        var at = columns.FindIndex(c => Same(c.Name, item.Subject));
                        var before = columns[at];
                        if (item.Reason!.StartsWith("type ", StringComparison.Ordinal))
                        {
                            if (MapColumn(s.Name, sc, singlePk && sc.IsPrimaryKey, true) is { } mapped)
                            {
                                columns[at] = before with { DataType = mapped.DataType };
                                changes++;
                            }
                        }
                        else if (item.Reason.Contains("nullable", StringComparison.Ordinal))
                        {
                            columns[at] = before with { IsNullable = sc.IsNullable };
                            changes++;
                        }
                        else
                        {
                            Comment($"not scripted {s.Name}.{sc.Name}: {item.Reason}");
                        }

                        break;
                    case (CrossEngineObject.Column, CrossEngineVerdict.OnlyInTarget) when options.DropExtraObjects:
                        columns.RemoveAll(c => Same(c.Name, item.Subject));
                        _notes.Add(new(MigrationNoteKind.DropsData, $"{s.Name}.{item.Subject}"));
                        changes++;
                        break;
                    case (CrossEngineObject.PrimaryKey, CrossEngineVerdict.OnlyInSource or CrossEngineVerdict.Different):
                        pk = [.. PkColumns(s).Select(TargetName)];
                        changes++;
                        break;
                    case (CrossEngineObject.PrimaryKey, CrossEngineVerdict.OnlyInTarget) when options.DropExtraObjects:
                        pk = [];
                        changes++;
                        break;
                    case (CrossEngineObject.ForeignKey, CrossEngineVerdict.OnlyInSource):
                        fks.Add(Fk(s, s.ForeignKeys.First(f => FkKey(f) == item.Subject), null));
                        changes++;
                        break;
                    case (CrossEngineObject.ForeignKey, CrossEngineVerdict.Different):
                        var sf = s.ForeignKeys.First(f => FkKey(f) == item.Subject);
                        var fi = fks.FindIndex(f => KeyOf(f.Columns, f.ReferencedTable, f.ReferencedColumns) == item.Subject);
                        fks[fi] = fks[fi] with { OnDelete = sf.OnDelete, OnUpdate = sf.OnUpdate };
                        changes++;
                        break;
                    case (CrossEngineObject.ForeignKey, CrossEngineVerdict.OnlyInTarget) when options.DropExtraObjects:
                        fks.RemoveAll(f => KeyOf(f.Columns, f.ReferencedTable, f.ReferencedColumns) == item.Subject);
                        changes++;
                        break;
                    case (CrossEngineObject.Index, CrossEngineVerdict.OnlyInSource):
                        indexes.Add(Index(s, s.Indexes.First(i => Join(i.Columns) == item.Subject && !IsPkIndex(i, s))));
                        changes++;
                        break;
                    case (CrossEngineObject.Index, CrossEngineVerdict.Different):
                        var si = s.Indexes.First(i => Join(i.Columns) == item.Subject && !IsPkIndex(i, s));
                        var ii = indexes.FindIndex(i => Join(i.Columns) == item.Subject);
                        indexes[ii] = indexes[ii] with { IsUnique = si.IsUnique };
                        changes++;
                        break;
                    case (CrossEngineObject.Index, CrossEngineVerdict.OnlyInTarget) when options.DropExtraObjects:
                        indexes.RemoveAll(i => Join(i.Columns) == item.Subject);
                        changes++;
                        break;
                }
            }

            if (changes == 0)
                return;
            var statements = _ddl.Alter(original, original with { Columns = columns, PrimaryKey = pk, Indexes = indexes, ForeignKeys = fks });
            Emit(_alters, statements);
            _changes += changes;
        }
    }
}
