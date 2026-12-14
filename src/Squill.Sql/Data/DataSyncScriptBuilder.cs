using System.Globalization;
using System.Text;
using Squill.Core;
using Squill.Core.Data.Compare;
using Squill.Sql.Ddl;
using Squill.Sql.Migration;

namespace Squill.Sql.Data;

/// <summary>Options of <see cref="DataSyncScriptBuilder.Build"/>.</summary>
public sealed record DataSyncOptions
{
    /// <summary>Gets a value indicating whether rows only in the target are deleted.</summary>
    public bool IncludeDeletes { get; init; } = true;

    /// <summary>Gets a value indicating whether the key is an identity column; SQL Server inserts are then wrapped in <c>SET IDENTITY_INSERT</c>.</summary>
    public bool IdentityInsert { get; init; }
}

/// <summary>Turns row differences into INSERT, UPDATE and DELETE statements that make the target table equal to the source.</summary>
public static class DataSyncScriptBuilder
{
    /// <summary>Rows per multi-row INSERT.</summary>
    public const int InsertBatchSize = 500;

    /// <summary>Largest string or binary literal written into a script.</summary>
    public const int MaxLiteralSize = 1_048_576;

    /// <summary>Builds the sync script of one table.</summary>
    /// <param name="dialect">The target engine.</param>
    /// <param name="schema">The schema of the target table, or <see langword="null"/>.</param>
    /// <param name="table">The target table name.</param>
    /// <param name="columns">Column names, in the order of the compared rows.</param>
    /// <param name="keyColumns">Indexes into <paramref name="columns"/> of the key columns.</param>
    /// <param name="differences">The differences from <see cref="RowComparer"/>; source and target rows are indexed like <paramref name="columns"/>.</param>
    /// <param name="options">What to include.</param>
    /// <returns>The script: deletes, then updates (changed columns only), then inserts. <see cref="MigrationScript.ChangeCount"/> counts the affected rows.</returns>
    /// <exception cref="InvalidOperationException">A single literal exceeds <see cref="MaxLiteralSize"/>.</exception>
    public static MigrationScript Build(
        DatabaseDialect dialect, string? schema, string table, IReadOnlyList<string> columns,
        IReadOnlyList<int> keyColumns, IEnumerable<RowDifference> differences, DataSyncOptions options)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(columns);
        ArgumentNullException.ThrowIfNull(keyColumns);
        ArgumentNullException.ThrowIfNull(differences);
        ArgumentNullException.ThrowIfNull(options);
        if (keyColumns.Count == 0)
            throw new ArgumentException("A data sync needs at least one key column.", nameof(keyColumns));

        var name = SqlQuoting.QualifiedName(schema, table, dialect);
        string Col(int c) => SqlQuoting.Quote(columns[c], dialect);
        string Where(object?[] row) => " WHERE " + string.Join(" AND ", keyColumns.Select(k =>
            Col(k) + (row[k] is null ? " IS NULL" : " = " + Literal(row[k], dialect))));

        var deletes = new List<string>();
        var updates = new List<string>();
        var inserts = new List<object?[]>();
        foreach (var d in differences)
        {
            switch (d.Kind)
            {
                case RowDifferenceKind.OnlyInTarget when options.IncludeDeletes:
                    deletes.Add($"DELETE FROM {name}{Where(d.Target!)};");
                    break;
                case RowDifferenceKind.Changed:
                    updates.Add($"UPDATE {name} SET {string.Join(", ", d.ChangedColumns.Select(c => $"{Col(c)} = {Literal(d.Source![c], dialect)}"))}{Where(d.Target ?? d.Source!)};");
                    break;
                case RowDifferenceKind.OnlyInSource:
                    inserts.Add(d.Source!);
                    break;
            }
        }

        var sb = new StringBuilder();
        foreach (var s in deletes.Concat(updates))
            sb.Append(s).Append('\n');

        var identity = options.IdentityInsert && dialect == DatabaseDialect.SqlServer && inserts.Count > 0;
        if (identity)
            sb.Append("SET IDENTITY_INSERT ").Append(name).Append(" ON;\n");
        var list = string.Join(", ", Enumerable.Range(0, columns.Count).Select(Col));
        // Oracle and Informix have no multi-row VALUES.
        var batch = dialect is DatabaseDialect.Oracle or DatabaseDialect.Informix ? 1 : InsertBatchSize;
        for (var i = 0; i < inserts.Count; i += batch)
        {
            var rows = inserts.Skip(i).Take(batch).Select(r => "(" + string.Join(", ", r.Select(v => Literal(v, dialect))) + ")");
            sb.Append("INSERT INTO ").Append(name).Append(" (").Append(list).Append(") VALUES ").AppendJoin(", ", rows).Append(";\n");
        }

        if (identity)
            sb.Append("SET IDENTITY_INSERT ").Append(name).Append(" OFF;\n");
        return new MigrationScript(sb.ToString(), deletes.Count + updates.Count + inserts.Count, []);
    }

    /// <summary>Formats a value as an inline SQL literal of the dialect.</summary>
    /// <param name="value">The value; <see langword="null"/> is <c>NULL</c>.</param>
    /// <param name="dialect">The target engine.</param>
    /// <returns>The literal text.</returns>
    /// <exception cref="InvalidOperationException">The value is larger than <see cref="MaxLiteralSize"/>.</exception>
    public static string Literal(object? value, DatabaseDialect dialect)
    {
        var inv = CultureInfo.InvariantCulture;
        switch (value)
        {
            case null:
                return "NULL";
            case bool b:
                return dialect is DatabaseDialect.PostgreSql or DatabaseDialect.MySql ? (b ? "TRUE" : "FALSE") : (b ? "1" : "0");
            case sbyte or byte or short or ushort or int or uint or long or ulong or decimal:
                return Convert.ToString(value, inv)!;
            case float f when float.IsFinite(f):
                return f.ToString("R", inv);
            case double d when double.IsFinite(d):
                return d.ToString("R", inv);
            case byte[] bytes:
                if (bytes.Length > MaxLiteralSize)
                    throw TooLarge();
                var hex = Convert.ToHexString(bytes);
                return dialect switch
                {
                    DatabaseDialect.PostgreSql => $"'\\x{hex}'",
                    DatabaseDialect.Sqlite => $"X'{hex}'",
                    DatabaseDialect.Oracle => bytes.Length == 0 ? "EMPTY_BLOB()" : $"HEXTORAW('{hex}')",
                    DatabaseDialect.MySql => bytes.Length == 0 ? "''" : "0x" + hex,
                    _ => "0x" + hex,
                };
        }

        var text = value switch
        {
            DateTime dt => dt.ToString("yyyy-MM-dd HH:mm:ss.FFFFFFF", inv),
            DateTimeOffset o => o.ToString("yyyy-MM-dd HH:mm:ss.FFFFFFF zzz", inv),
            DateOnly d => d.ToString("yyyy-MM-dd", inv),
            TimeOnly t => t.ToString("HH:mm:ss.FFFFFFF", inv),
            IFormattable f => f.ToString(null, inv),
            _ => value.ToString() ?? "",
        };
        if (text.Length > MaxLiteralSize)
            throw TooLarge();
        if (dialect == DatabaseDialect.Oracle && value is DateTime or DateTimeOffset or DateOnly)
            return (value is DateOnly ? "DATE " : "TIMESTAMP ") + SqlQuoting.Literal(text);
        if (dialect == DatabaseDialect.MySql)
            text = text.Replace("\\", "\\\\", StringComparison.Ordinal);
        var quoted = SqlQuoting.Literal(text);
        return dialect == DatabaseDialect.SqlServer && value is string ? "N" + quoted : quoted;
    }

    private static InvalidOperationException TooLarge() =>
        new($"A value is larger than {MaxLiteralSize} bytes and cannot be written as a SQL literal; exclude that column or sync the table by another means.");
}
