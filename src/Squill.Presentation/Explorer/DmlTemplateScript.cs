using System.Text;
using Squill.Core;
using Squill.Sql.Ddl;

namespace Squill.Presentation.Explorer;

/// <summary>The statement an explorer table is scripted as.</summary>
public enum DmlTemplateKind
{
    /// <summary>A <c>SELECT</c> of every column.</summary>
    Select,

    /// <summary>An <c>INSERT</c> with a parameter per column.</summary>
    Insert,

    /// <summary>An <c>UPDATE</c> of every non-key column, keyed by the primary key.</summary>
    Update,

    /// <summary>A <c>DELETE</c> keyed by the primary key.</summary>
    Delete,
}

/// <summary>Builds the statement templates of the explorer's "Script as" items: every column, <c>:column</c> parameters for values, the primary key in <c>WHERE</c>.</summary>
public static class DmlTemplateScript
{
    /// <summary>Builds a template.</summary>
    /// <param name="kind">The statement.</param>
    /// <param name="dialect">The engine, for identifier quoting.</param>
    /// <param name="table">The table or view; computed columns are left out of the writes.</param>
    /// <returns>The statement; without a primary key the <c>WHERE</c> holds the placeholder <c>&lt;condition&gt;</c>, which does not run until it is replaced.</returns>
    public static string Build(DmlTemplateKind kind, DatabaseDialect dialect, TableInfo table)
    {
        ArgumentNullException.ThrowIfNull(table);
        var name = SqlQuoting.QualifiedName(table.Schema, table.Name, dialect);
        string Q(ColumnDefinition c) => SqlQuoting.Quote(c.Name, dialect);
        var writable = table.Columns.Where(c => !c.IsGenerated).ToList();
        var keys = table.Columns.Where(c => c.IsPrimaryKey).ToList();
        var where = "WHERE " + (keys.Count == 0 ? "<condition>" : string.Join(" AND ", keys.Select(c => $"{Q(c)} = {Parameter(c)}")));
        var sb = new StringBuilder();
        switch (kind)
        {
            case DmlTemplateKind.Select:
                sb.Append("SELECT ").AppendJoin(", ", table.Columns.Select(Q)).Append("\nFROM ").Append(name).Append(';');
                break;
            case DmlTemplateKind.Insert:
                sb.Append("INSERT INTO ").Append(name).Append(" (").AppendJoin(", ", writable.Select(Q)).Append(")\nVALUES (")
                    .AppendJoin(", ", writable.Select(Parameter)).Append(");");
                break;
            case DmlTemplateKind.Update:
                var sets = writable.Where(c => !c.IsPrimaryKey).ToList();
                if (sets.Count == 0)
                    sets = writable;
                sb.Append("UPDATE ").Append(name).Append("\nSET ").AppendJoin(",\n    ", sets.Select(c => $"{Q(c)} = {Parameter(c)}")).Append('\n').Append(where).Append(';');
                break;
            default:
                sb.Append("DELETE FROM ").Append(name).Append('\n').Append(where).Append(';');
                break;
        }

        return sb.ToString();
    }

    // :name with every character that is not a letter, digit or underscore replaced, so the named-parameter panel finds it.
    private static string Parameter(ColumnDefinition column) =>
        ":" + string.Concat(column.Name.Select(ch => char.IsLetterOrDigit(ch) || ch == '_' ? ch : '_'));
}
