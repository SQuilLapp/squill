using System.Text;
using System.Text.RegularExpressions;
using Squill.Core;
using Squill.Sql.Lexing;

namespace Squill.Presentation.Query;

/// <summary>Finds the named parameters of a statement and rewrites them to the <c>@name</c> form every provider binds.</summary>
public static partial class ParameterScanner
{
    [GeneratedRegex(@"\$\{([A-Za-z_][A-Za-z0-9_]*)\}", RegexOptions.CultureInvariant)]
    private static partial Regex VariablePattern();

    /// <summary>Lists the distinct named parameters of a statement.</summary>
    /// <param name="sql">The statement text.</param>
    /// <param name="dialect">Dialect used to tokenize, so strings and comments are ignored.</param>
    /// <returns>Names without sigil, in first-appearance order.</returns>
    public static IReadOnlyList<string> Scan(string sql, DatabaseDialect dialect)
    {
        ArgumentNullException.ThrowIfNull(sql);
        List<string> names = [];
        foreach (var (_, name) in Named(Mask(sql), dialect))
        {
            if (!names.Contains(name))
                names.Add(name);
        }

        return names;
    }

    /// <summary>Tells whether a statement uses positional parameters (<c>?</c>, <c>$1</c>), which are not supported.</summary>
    /// <param name="sql">The statement text.</param>
    /// <param name="dialect">Dialect used to tokenize.</param>
    /// <returns><see langword="true"/> when a positional parameter token exists.</returns>
    public static bool HasPositional(string sql, DatabaseDialect dialect)
    {
        ArgumentNullException.ThrowIfNull(sql);
        foreach (var token in SqlTokenizers.For(dialect).Tokenize(sql))
        {
            if (token.Kind == TokenKind.Parameter && NameOf(token.Text(sql)) is null)
                return true;
        }

        return false;
    }

    /// <summary>Rewrites every <c>:name</c> and <c>$name</c> parameter to <c>@name</c>.</summary>
    /// <param name="sql">The statement text.</param>
    /// <param name="dialect">Dialect used to tokenize.</param>
    /// <returns>The text to send to the provider.</returns>
    public static string Rewrite(string sql, DatabaseDialect dialect)
    {
        ArgumentNullException.ThrowIfNull(sql);
        var builder = new StringBuilder(sql.Length);
        var last = 0;
        foreach (var (token, name) in Named(sql, dialect))
        {
            builder.Append(sql, last, token.Start - last).Append('@').Append(name);
            last = token.End;
        }

        return builder.Append(sql, last, sql.Length - last).ToString();
    }

    /// <summary>Lists the distinct <c>${name}</c> text variables of a statement, comments excluded.</summary>
    /// <param name="sql">The statement text.</param>
    /// <param name="dialect">Dialect used to tokenize, so comments are ignored.</param>
    /// <returns>Names without the <c>${}</c> wrapper, in first-appearance order.</returns>
    public static IReadOnlyList<string> Variables(string sql, DatabaseDialect dialect)
    {
        ArgumentNullException.ThrowIfNull(sql);
        List<string> names = [];
        foreach (var match in VariableMatches(sql, dialect))
        {
            if (!names.Contains(match.Groups[1].Value))
                names.Add(match.Groups[1].Value);
        }

        return names;
    }

    /// <summary>Replaces every <c>${name}</c> by its value, verbatim and unquoted; a variable without a value is left as is.</summary>
    /// <param name="sql">The statement text.</param>
    /// <param name="dialect">Dialect used to tokenize, so comments are left alone.</param>
    /// <param name="values">Values keyed by <c>${name}</c>.</param>
    /// <returns>The statement with its variables expanded.</returns>
    public static string Substitute(string sql, DatabaseDialect dialect, IReadOnlyDictionary<string, ParameterValue> values)
    {
        ArgumentNullException.ThrowIfNull(sql);
        var builder = new StringBuilder(sql.Length);
        var last = 0;
        foreach (var match in VariableMatches(sql, dialect))
        {
            if (!values.TryGetValue(match.Value, out var value) || value.Text is null)
                continue;
            builder.Append(sql, last, match.Index - last).Append(value.Text);
            last = match.Index + match.Length;
        }

        return builder.Append(sql, last, sql.Length - last).ToString();
    }

    // Same length, so token offsets stay valid; keeps ${name} from being read as a parameter.
    private static string Mask(string sql) =>
        sql.Contains("${", StringComparison.Ordinal)
            ? VariablePattern().Replace(sql, m => new string('_', m.Length))
            : sql;

    private static List<Match> VariableMatches(string sql, DatabaseDialect dialect)
    {
        List<Match> found = [];
        if (!sql.Contains("${", StringComparison.Ordinal))
            return found;
        var comments = SqlTokenizers.For(dialect).Tokenize(sql)
            .Where(t => t.Kind is TokenKind.LineComment or TokenKind.BlockComment).ToList();
        foreach (Match match in VariablePattern().Matches(sql))
        {
            if (!comments.Exists(c => match.Index >= c.Start && match.Index < c.End))
                found.Add(match);
        }

        return found;
    }

    private static IEnumerable<(Token Token, string Name)> Named(string sql, DatabaseDialect dialect)
    {
        foreach (var token in SqlTokenizers.For(dialect).Tokenize(sql))
        {
            if (token.Kind == TokenKind.Parameter && NameOf(token.Text(sql)) is { } name)
                yield return (token, name);
        }
    }

    // "{name:Type}" is ClickHouse's own form; the type is dropped because the provider types the value it binds.
    private static string? NameOf(string text) =>
        text.Length > 1 && text[0] == '{' ? text[1..text.IndexOf(':', StringComparison.Ordinal)].Trim()
        : text.Length > 1 && text[0] is ':' or '@' or '$' && !char.IsAsciiDigit(text[1]) ? text[1..] : null;
}
