using System.Text.RegularExpressions;

namespace Squill.Data.ClickHouse;

/// <summary>Classifies ClickHouse statements by their first keyword.</summary>
internal static partial class ClickHouseStatements
{
    [GeneratedRegex(@"\s+FORMAT\s+[A-Za-z0-9_]+\s*;?\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TrailingFormat();

    /// <summary>Removes a trailing <c>FORMAT name</c> clause, which would override the result format the driver reads.</summary>
    /// <param name="sql">Statement text.</param>
    /// <returns>The statement without the clause; unchanged for writes (their <c>FORMAT</c> names an input format) and when there is none. shortcut: a trailing <c>format x</c> inside an unterminated literal is also cut, not worth a lexer.</returns>
    public static string StripFormat(string sql) => IsWrite(sql) ? sql : TrailingFormat().Replace(sql, "");

    /// <summary>Tells whether a statement is an <c>insert</c>, <c>update</c> or <c>delete</c>.</summary>
    /// <param name="sql">Statement text; leading whitespace and <c>--</c> / <c>/* */</c> comments are skipped.</param>
    /// <returns><c>true</c> when the first keyword is <c>insert</c>, <c>update</c> or <c>delete</c> (any case).</returns>
    public static bool IsWrite(string sql)
    {
        var i = 0;
        while (i < sql.Length)
        {
            if (char.IsWhiteSpace(sql[i]))
                i++;
            else if (sql.AsSpan(i).StartsWith("--", StringComparison.Ordinal))
            {
                var end = sql.IndexOf('\n', i);
                i = end < 0 ? sql.Length : end + 1;
            }
            else if (sql.AsSpan(i).StartsWith("/*", StringComparison.Ordinal))
            {
                var end = sql.IndexOf("*/", i + 2, StringComparison.Ordinal);
                i = end < 0 ? sql.Length : end + 2;
            }
            else
                break;
        }

        var start = i;
        while (i < sql.Length && char.IsAsciiLetter(sql[i]))
            i++;
        var word = sql.AsSpan(start, i - start);
        return word.Equals("insert", StringComparison.OrdinalIgnoreCase)
            || word.Equals("update", StringComparison.OrdinalIgnoreCase)
            || word.Equals("delete", StringComparison.OrdinalIgnoreCase);
    }
}
