using System.Globalization;
using System.Text;
using System.Text.Json;
using Squill.Core;
using Squill.Core.Editing;
using Squill.Sql.Ddl;

namespace Squill.Presentation.Results;

/// <summary>Formats the selected rows of a grid as clipboard text: TSV, CSV, JSON, Markdown, or SQL statements with literals written per dialect.</summary>
public static class RowTextFormats
{
    /// <summary>The most rows one copy writes.</summary>
    public const int MaxRows = 10_000;

    /// <summary>Returns whether a format can be produced.</summary>
    /// <param name="format">The format.</param>
    /// <param name="target">The editable source table of the result, or <see langword="null"/> when unknown.</param>
    /// <returns><see langword="false"/> for <see cref="RowTextFormat.Update"/> and <see cref="RowTextFormat.Delete"/> without a table that has a primary key.</returns>
    public static bool IsAvailable(RowTextFormat format, EditTarget? target) =>
        format is not (RowTextFormat.Update or RowTextFormat.Delete) || target is { KeyColumns.Count: > 0 };

    /// <summary>Formats the selected rows.</summary>
    /// <param name="format">The format.</param>
    /// <param name="selection">The selection; its columns and rows are written (whole-column selections add the header to TSV).</param>
    /// <param name="source">The data the selection refers to.</param>
    /// <param name="dialect">The engine, for identifier quoting and literals of the SQL formats.</param>
    /// <param name="target">The editable source table of the result, or <see langword="null"/> when unknown.</param>
    /// <returns>The text, at most <see cref="MaxRows"/> rows of it.</returns>
    public static RowTextResult Format(RowTextFormat format, GridSelection selection, IGridDataSource source, DatabaseDialect dialect, EditTarget? target)
    {
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(source);
        if (!selection.HasSelection || source.RowCount == 0 || !IsAvailable(format, target))
            return new RowTextResult("", 0, false);
        var first = selection.FirstRow(source.RowCount);
        var total = Math.Min(selection.LastRow(source.RowCount), source.RowCount - 1) - first + 1;
        var rows = Math.Min(total, MaxRows);
        var capped = total > MaxRows;
        var lastColumn = Math.Min(selection.LastColumn, source.Columns.Count - 1);
        var columns = Enumerable.Range(selection.FirstColumn, lastColumn - selection.FirstColumn + 1).ToList();
        var text = format switch
        {
            RowTextFormat.Tsv => selection.ToTsv(source, MaxRows),
            RowTextFormat.Csv => Csv(source, columns, first, rows),
            RowTextFormat.Json => Json(source, columns, first, rows),
            RowTextFormat.Markdown => Markdown(source, columns, first, rows),
            RowTextFormat.SqlInList => InList(source, columns[0], first, rows, dialect),
            _ => Statements(format, source, columns, first, rows, dialect, target),
        };
        return new RowTextResult(text, rows, capped);
    }

    private static string Csv(IGridDataSource source, List<int> columns, long first, long rows)
    {
        var sb = new StringBuilder();
        Line(sb, columns.Select(c => (string?)source.Columns[c].Name));
        for (var r = first; r < first + rows; r++)
            Line(sb, columns.Select(c => CsvResultExporter.FormatCell(source.GetCell(r, c), source.Columns[c])));
        return sb.ToString();

        static void Line(StringBuilder sb, IEnumerable<string?> fields)
        {
            var firstField = true;
            foreach (var f in fields)
            {
                if (!firstField)
                    sb.Append(',');
                firstField = false;
                CsvResultExporter.AppendField(sb, f);
            }

            sb.Append("\r\n");
        }
    }

    private static string Json(IGridDataSource source, List<int> columns, long first, long rows)
    {
        var infos = columns.Select(c => source.Columns[c]).ToList();
        var names = JsonResultExporter.UniqueNames(infos);
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartArray();
            for (var r = first; r < first + rows; r++)
            {
                writer.WriteStartObject();
                for (var i = 0; i < columns.Count; i++)
                {
                    writer.WritePropertyName(names[i]);
                    JsonResultExporter.WriteValue(writer, source.GetCell(r, columns[i]), infos[i]);
                }

                writer.WriteEndObject();
            }

            writer.WriteEndArray();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static string Markdown(IGridDataSource source, List<int> columns, long first, long rows)
    {
        var sb = new StringBuilder();
        sb.Append("| ").AppendJoin(" | ", columns.Select(c => MdEscape(source.Columns[c].Name))).Append(" |\n");
        sb.Append("| ").AppendJoin(" | ", columns.Select(_ => "---")).Append(" |\n");
        for (var r = first; r < first + rows; r++)
            sb.Append("| ").AppendJoin(" | ", columns.Select(c => MdEscape(CellFormatter.Format(source.GetCell(r, c), source.Columns[c]) ?? ""))).Append(" |\n");
        return sb.ToString();
    }

    private static string MdEscape(string text) =>
        text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("|", "\\|", StringComparison.Ordinal)
            .Replace("\r\n", "<br>", StringComparison.Ordinal).Replace("\n", "<br>", StringComparison.Ordinal).Replace("\r", "<br>", StringComparison.Ordinal);

    private static string InList(IGridDataSource source, int column, long first, long rows, DatabaseDialect dialect)
    {
        var values = new List<string>();
        for (var r = first; r < first + rows; r++)
            values.Add(Literal(source.GetCell(r, column), source.Columns[column], dialect));
        return "(" + string.Join(", ", values) + ")";
    }

    private static string Statements(RowTextFormat format, IGridDataSource source, List<int> columns, long first, long rows, DatabaseDialect dialect, EditTarget? target)
    {
        var table = target is null ? "table_name" : SqlQuoting.QualifiedName(target.Schema, target.Table, dialect);

        // With a table known only its mapped columns are written, named as in the table.
        string Name(int c) => target?.ByOrdinal(c)?.Definition.Name ?? source.Columns[c].Name;
        var written = columns.Where(c => target is null || target.IsEditable(c)).ToList();
        var keyOrdinals = target is null
            ? []
            : target.KeyColumns.Select(k => target.Columns.First(x => string.Equals(x.Definition.Name, k, StringComparison.Ordinal)).ResultOrdinal).ToList();
        var sb = new StringBuilder();
        for (var r = first; r < first + rows; r++)
        {
            var row = r;
            string Value(int c) => Literal(source.GetCell(row, c), source.Columns[c], dialect);
            string Where() => " WHERE " + string.Join(" AND ", keyOrdinals.Select(k =>
                SqlQuoting.Quote(Name(k), dialect) + (source.GetCell(row, k) is null ? " IS NULL" : " = " + Value(k))));
            switch (format)
            {
                case RowTextFormat.Insert:
                    sb.Append("INSERT INTO ").Append(table).Append(" (")
                        .AppendJoin(", ", written.Select(c => SqlQuoting.Quote(Name(c), dialect))).Append(") VALUES (")
                        .AppendJoin(", ", written.Select(Value)).Append(");\n");
                    break;
                case RowTextFormat.Update:
                    // The selected non-key columns; when only key cells are selected, every non-key column.
                    var sets = written.Where(c => !keyOrdinals.Contains(c)).ToList();
                    if (sets.Count == 0)
                        sets = [.. target!.Columns.Select(x => x.ResultOrdinal).Where(c => !keyOrdinals.Contains(c))];
                    if (sets.Count == 0)
                        break;
                    sb.Append("UPDATE ").Append(table).Append(" SET ")
                        .AppendJoin(", ", sets.Select(c => $"{SqlQuoting.Quote(Name(c), dialect)} = {Value(c)}")).Append(Where()).Append(";\n");
                    break;
                default:
                    sb.Append("DELETE FROM ").Append(table).Append(Where()).Append(";\n");
                    break;
            }
        }

        return sb.ToString();
    }

    /// <summary>Writes a cell value as a SQL literal of the engine.</summary>
    /// <param name="value">The cell value.</param>
    /// <param name="column">The column the value belongs to.</param>
    /// <param name="dialect">The engine.</param>
    /// <returns>The literal: <c>NULL</c>, a number, a boolean, a hex string for binary, a quoted string for text, dates and everything else.</returns>
    internal static string Literal(object? value, ColumnInfo column, DatabaseDialect dialect)
    {
        switch (value)
        {
            case null:
                return "NULL";
            case bool b:
                return dialect is DatabaseDialect.PostgreSql or DatabaseDialect.MySql ? (b ? "TRUE" : "FALSE") : (b ? "1" : "0");
            case sbyte or byte or short or ushort or int or uint or long or ulong or decimal:
                return Convert.ToString(value, CultureInfo.InvariantCulture)!;
            case float f when float.IsFinite(f):
                return f.ToString("R", CultureInfo.InvariantCulture);
            case double d when double.IsFinite(d):
                return d.ToString("R", CultureInfo.InvariantCulture);
            case byte[] bytes:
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

        var text = CellFormatter.Format(value, column) ?? "";
        if (dialect == DatabaseDialect.Oracle && value is DateTime or DateTimeOffset or DateOnly && !text.StartsWith("0000-", StringComparison.Ordinal))
            return (value is DateOnly ? "DATE " : "TIMESTAMP ") + SqlQuoting.Literal(text);
        if (dialect == DatabaseDialect.MySql)
            text = text.Replace("\\", "\\\\", StringComparison.Ordinal);
        var quoted = SqlQuoting.Literal(text);
        return dialect == DatabaseDialect.SqlServer && value is string ? "N" + quoted : quoted;
    }
}
