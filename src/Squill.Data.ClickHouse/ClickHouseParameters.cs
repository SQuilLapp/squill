using System.Globalization;
using System.Text;

namespace Squill.Data.ClickHouse;

/// <summary>Rewrites <c>@name</c> placeholders to ClickHouse's typed <c>{name:Type}</c> syntax.</summary>
internal static class ClickHouseParameters
{
    /// <summary>Maps the CLR type of a value to the ClickHouse type used in the placeholder.</summary>
    /// <param name="value">The parameter value; <c>null</c> is sent as a nullable string.</param>
    /// <returns>The ClickHouse type name.</returns>
    public static string TypeOf(object? value) => value switch
    {
        null or DBNull => "Nullable(String)",
        string or char => "String",
        bool => "Bool",
        byte => "UInt8",
        sbyte => "Int8",
        short => "Int16",
        ushort => "UInt16",
        int => "Int32",
        uint => "UInt32",
        long => "Int64",
        ulong => "UInt64",
        float => "Float32",
        double => "Float64",
        decimal => "Decimal(38, 9)",
        DateTime or DateTimeOffset => "DateTime64(3)",
        Guid => "UUID",
        // shortcut: other CLR types (byte[], arrays, TimeSpan) are sent as text; add a mapping when a card needs one.
        _ => "String",
    };

    /// <summary>Rewrites every <c>@name</c> that names a parameter, outside string literals, quoted identifiers and comments.</summary>
    /// <param name="sql">Statement text with <c>@name</c> placeholders.</param>
    /// <param name="parameters">Parameters; an <c>@name</c> without a parameter is left alone.</param>
    /// <returns>The rewritten text.</returns>
    public static string Rewrite(string sql, IReadOnlyList<QueryParameter> parameters)
    {
        if (parameters.Count == 0)
            return sql;
        var types = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var p in parameters)
            types[p.Name.TrimStart('@')] = TypeOf(p.Value);
        var sb = new StringBuilder(sql.Length + 16);
        var i = 0;
        while (i < sql.Length)
        {
            var c = sql[i];
            if (c is '\'' or '"' or '`')
            {
                var end = SkipQuoted(sql, i, c);
                sb.Append(sql, i, end - i);
                i = end;
            }
            else if (c == '-' && i + 1 < sql.Length && sql[i + 1] == '-')
            {
                var end = sql.IndexOf('\n', i);
                end = end < 0 ? sql.Length : end;
                sb.Append(sql, i, end - i);
                i = end;
            }
            else if (c == '/' && i + 1 < sql.Length && sql[i + 1] == '*')
            {
                var end = sql.IndexOf("*/", i + 2, StringComparison.Ordinal);
                end = end < 0 ? sql.Length : end + 2;
                sb.Append(sql, i, end - i);
                i = end;
            }
            else if (c == '@' && i + 1 < sql.Length && (char.IsLetter(sql[i + 1]) || sql[i + 1] == '_'))
            {
                var end = i + 1;
                while (end < sql.Length && (char.IsLetterOrDigit(sql[end]) || sql[end] == '_'))
                    end++;
                var name = sql[(i + 1)..end];
                if (types.TryGetValue(name, out var type))
                    sb.Append(CultureInfo.InvariantCulture, $"{{{name}:{type}}}");
                else
                    sb.Append(sql, i, end - i);
                i = end;
            }
            else
            {
                sb.Append(c);
                i++;
            }
        }

        return sb.ToString();
    }

    // A quote is escaped by doubling it or by a backslash (ClickHouse accepts both).
    private static int SkipQuoted(string sql, int start, char quote)
    {
        var i = start + 1;
        while (i < sql.Length)
        {
            if (sql[i] == '\\')
                i += 2;
            else if (sql[i] == quote)
            {
                if (i + 1 < sql.Length && sql[i + 1] == quote)
                    i += 2;
                else
                    return i + 1;
            }
            else
                i++;
        }

        return sql.Length;
    }

    /// <summary>Converts a parameter value to what <c>ClickHouse.Client</c> binds for the type chosen by <see cref="TypeOf"/>.</summary>
    /// <param name="value">The parameter value.</param>
    /// <returns>The value to bind.</returns>
    public static object? Bindable(object? value) => value switch
    {
        DBNull => null,
        char c => c.ToString(),
        DateTimeOffset o => o.UtcDateTime,
        string or null or bool or byte or sbyte or short or ushort or int or uint or long or ulong or float or double or decimal or DateTime or Guid => value,
        _ => Convert.ToString(value, CultureInfo.InvariantCulture),
    };
}
