using System.Collections.Frozen;
using Squill.Sql.Keywords;

namespace Squill.Sql.Lexing;

/// <summary>
/// Tokenizer for ClickHouse: backtick and double-quote identifiers and single-quote strings with backslash escapes, <c>#</c> and <c>--</c> line comments,
/// nesting <c>/* */</c> comments, <c>::</c>, <c>{name:Type}</c> server-side parameters and the <c>@name</c> form SQuilL binds.
/// </summary>
public sealed class ClickHouseTokenizer : SqlTokenizerBase
{
    /// <inheritdoc />
    protected override FrozenSet<string> Keywords => ClickHouseKeywords.Words;

    /// <inheritdoc />
    protected override bool TryReadSpecial(string text, int pos, out Token token)
    {
        var c = text[pos];
        var next = pos + 1 < text.Length ? text[pos + 1] : '\0';
        token = default;

        if (c is '\'' or '"' or '`')
        {
            token = new Token(c == '\'' ? TokenKind.StringLiteral : TokenKind.QuotedIdentifier, pos, ReadBackslashQuoted(text, pos) - pos);
        }
        else if (c == '#' && (pos + 1 >= text.Length || char.IsWhiteSpace(next) || next == '!'))
        {
            // The server reads "#" as a comment only before a space or "!" ("#c" is a syntax error), so only that form is one.
            var end = text.AsSpan(pos).IndexOfAny('\r', '\n');
            token = new Token(TokenKind.LineComment, pos, end < 0 ? text.Length - pos : end);
        }
        else if (c == '/' && next == '*')
        {
            token = new Token(TokenKind.BlockComment, pos, ReadNestedComment(text, pos) - pos);
        }
        else if (c == ':' && next == ':')
        {
            token = new Token(TokenKind.Operator, pos, 2);
        }
        else if (c == '{')
        {
            var end = ReadTypedParameter(text, pos);
            if (end > 0)
            {
                token = new Token(TokenKind.Parameter, pos, end - pos);
            }
        }
        else if (c == '@' && IsIdentifierStart(next))
        {
            var end = pos + 2;
            while (end < text.Length && IsIdentifierPart(text[end]))
            {
                end++;
            }

            token = new Token(TokenKind.Parameter, pos, end - pos);
        }

        return token.Length > 0;
    }

    // "{name:Type}": the name is an identifier, the type runs to the closing brace outside quotes. 0 when the text is not that form (a map literal).
    private int ReadTypedParameter(string text, int pos)
    {
        var i = pos + 1;
        while (i < text.Length && text[i] == ' ')
        {
            i++;
        }

        if (i >= text.Length || !IsIdentifierStart(text[i]))
        {
            return 0;
        }

        while (i < text.Length && IsIdentifierPart(text[i]))
        {
            i++;
        }

        while (i < text.Length && text[i] == ' ')
        {
            i++;
        }

        if (i >= text.Length || text[i] != ':')
        {
            return 0;
        }

        for (i++; i < text.Length; i++)
        {
            if (text[i] == '}')
            {
                return i + 1;
            }

            if (text[i] == '\'')
            {
                i = ReadBackslashQuoted(text, i) - 1;
            }
            else if (text[i] is '\r' or '\n' or '{' or ';')
            {
                return 0;
            }
        }

        return 0;
    }

    // A quote ends at its first unescaped match; a doubled quote or a backslash escapes. Unterminated runs to the end.
    private static int ReadBackslashQuoted(string text, int pos)
    {
        var quote = text[pos];
        var i = pos + 1;
        while (i < text.Length)
        {
            if (text[i] == '\\')
            {
                i += 2;
            }
            else if (text[i] == quote)
            {
                if (i + 1 < text.Length && text[i + 1] == quote)
                {
                    i += 2;
                    continue;
                }

                return i + 1;
            }
            else
            {
                i++;
            }
        }

        return text.Length;
    }
}
