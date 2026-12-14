using Squill.Core;
using Squill.Sql.Analysis;
using Squill.Sql.Completion;
using Squill.Sql.Lexing;
using Squill.Sql.Syntax;

namespace Squill.Sql.Refactoring;

/// <summary>Computes the edits that rename a table or a column in a script; an occurrence it cannot tie to the target is reported, never edited.</summary>
public static class RenamePlanner
{
    /// <summary>Plans the rename of <paramref name="target"/> to <paramref name="newName"/> in <paramref name="text"/>.</summary>
    /// <param name="text">The script text.</param>
    /// <param name="dialect">The dialect of the script, which decides tokens and quoting.</param>
    /// <param name="target">The table or column to rename.</param>
    /// <param name="newName">The new, unquoted name.</param>
    /// <param name="schema">The loaded schema, or <see langword="null"/>; it lets unqualified columns resolve.</param>
    /// <returns>The edits and the skipped occurrences. A text that does not parse only gets its qualified names edited.</returns>
    /// <exception cref="ArgumentException"><paramref name="newName"/> is empty.</exception>
    public static RenamePlan Plan(string text, DatabaseDialect dialect, RenameTarget target, string newName, SchemaSnapshot? schema)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(newName);
        var script = SqlParser.Parse(text, dialect);
        var parsed = script.Diagnostics.Count == 0;
        var tokens = SqlTokenizers.For(dialect).Tokenize(text);
        var edits = new List<RenameEdit>();
        var skipped = new List<RenameSkip>();
        for (var i = 0; i < tokens.Count; i++)
        {
            var token = tokens[i];
            if (token.Kind is not (TokenKind.Identifier or TokenKind.QuotedIdentifier) || !Same(Unquote(token, text), target.Name))
            {
                continue;
            }

            var range = new TextRange(token.Start, token.Length);
            var verdict = parsed ? Resolve(script, token, target, schema) : Qualified(tokens, i, text, target);
            if (verdict == Verdict.Edit)
            {
                edits.Add(new RenameEdit(range, Spell(token, text, newName, dialect)));
            }
            else if (verdict != Verdict.Other)
            {
                skipped.Add(new RenameSkip(range, verdict == Verdict.Unparsed ? "unparsed" : "unresolved"));
            }
        }

        return new RenamePlan(edits, skipped);
    }

    private enum Verdict
    {
        Edit,
        Other,
        Unresolved,
        Unparsed,
    }

    private static Verdict Resolve(SqlScript script, Token token, RenameTarget target, SchemaSnapshot? schema)
    {
        if (SqlSymbolResolver.SymbolAt(script, token.Start, schema) is not { } symbol)
        {
            return Verdict.Unresolved;
        }

        var hit = target.Kind == RenameTargetKind.Table
            ? symbol.Kind is SqlSymbolKind.Table or SqlSymbolKind.View && Same(symbol.Name, target.Name)
            : symbol.Kind == SqlSymbolKind.Column && Same(symbol.Name, target.Name) && Same(symbol.Table, target.Table);
        var schemaOk = target.Schema is null || symbol.Schema is null || Same(symbol.Schema, target.Schema);
        return hit && schemaOk ? Verdict.Edit : Verdict.Other;
    }

    /// <summary>Without a tree, only <c>qualifier.name</c> can be trusted: the schema of a table, or the table of a column.</summary>
    private static Verdict Qualified(IReadOnlyList<Token> tokens, int index, string text, RenameTarget target)
    {
        var before = tokens.Take(index).Where(t => t.Kind is not (TokenKind.Whitespace or TokenKind.LineComment or TokenKind.BlockComment)).TakeLast(2).ToList();
        var qualifier = target.Kind == RenameTargetKind.Table ? target.Schema : target.Table;
        return before is [{ Kind: TokenKind.Identifier or TokenKind.QuotedIdentifier } owner, var dot]
            && dot.Text(text) == "." && qualifier is not null && Same(Unquote(owner, text), qualifier)
            ? Verdict.Edit
            : Verdict.Unparsed;
    }

    /// <summary>Keeps the quote characters of a quoted occurrence; a bare one is quoted only when the new name needs it.</summary>
    private static string Spell(Token token, string text, string newName, DatabaseDialect dialect) => token.Kind switch
    {
        TokenKind.QuotedIdentifier when text[token.Start] == '`' => "`" + newName.Replace("`", "``", StringComparison.Ordinal) + "`",
        TokenKind.QuotedIdentifier when text[token.Start] == '[' => "[" + newName.Replace("]", "]]", StringComparison.Ordinal) + "]",
        TokenKind.QuotedIdentifier => "\"" + newName.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"",
        _ => IdentifierQuoting.Quote(newName, dialect),
    };

    private static string Unquote(Token token, string text)
    {
        var word = token.Text(text);
        return token.Kind == TokenKind.QuotedIdentifier && word.Length >= 2 ? word[1..^1] : word;
    }

    private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
