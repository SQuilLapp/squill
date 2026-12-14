using Squill.Core;
using Squill.Sql.Lexing;

namespace Squill.Sql.Syntax;

/// <summary>Recursive-descent parser for queries that never throws and always returns a tree.</summary>
/// <param name="core">The token cursor to read from and report to.</param>
internal sealed class SelectParser(SqlParserCore core)
{
    private readonly ExpressionParser _expressions = new(core);

    /// <summary>Parses the rest of the cursor as one statement; anything but a query becomes an <see cref="UnknownStatement"/>.</summary>
    /// <returns>The statement node.</returns>
    public Statement ParseStatement()
    {
        var first = core.Peek();
        if (!(core.IsWord(first, "SELECT") || core.IsWord(first, "WITH") || core.IsPunct(first, '(')))
        {
            SkipRest();
            return new UnknownStatement(null, first.Start, Math.Max(0, core.LastEnd - first.Start));
        }

        var result = ParseQuery();
        if (!core.AtEnd)
        {
            var extra = core.Peek();
            core.Report(extra.Start, extra.Length, $"Unexpected '{core.TextOf(extra)}'", SqlMessageCodes.Unexpected, core.TextOf(extra));
            SkipRest();
            result = result with { Length = core.LastEnd - result.Start };
        }

        return result;
    }

    /// <summary>Parses a query after its opening parenthesis and consumes the closing one.</summary>
    /// <returns>The query node.</returns>
    public Statement ParseParenthesizedQuery()
    {
        var query = ParseQuery();
        if (!core.IsPunct(core.Peek(), ')') && !core.AtEnd)
        {
            var extra = core.Peek();
            core.Report(extra.Start, extra.Length, $"Unexpected '{core.TextOf(extra)}'", SqlMessageCodes.Unexpected, core.TextOf(extra));
            core.SkipToCloseParen();
        }

        core.Expect(')');
        return query;
    }

    private void SkipRest()
    {
        while (!core.AtEnd)
        {
            core.Next();
        }
    }

    /// <summary>Parses a query (with its <c>WITH</c> prefix) and stops after it.</summary>
    /// <returns>The query node.</returns>
    public Statement ParseQuery()
    {
        var start = core.Peek().Start;
        var ctes = new List<CommonTableExpr>();
        if (core.Match("WITH"))
        {
            core.Match("RECURSIVE");
            do
            {
                if (core.Dialect == DatabaseDialect.ClickHouse && !IsCteStart())
                {
                    // WITH <expression> AS <name>: a scalar alias, not modeled (shortcut: the alias is not resolved in later clauses)
                    _expressions.ParseExpression();
                    ParseAlias(allowStringAfterAs: false);
                    continue;
                }

                ctes.Add(ParseCte());
            }
            while (core.MatchPunct(','));
        }

        var body = ParseSetOperations();
        return ctes.Count == 0 ? body : AttachCtes(body, ctes, start, core.LastEnd);
    }

    // name AS ( or name (cols) AS (: a CTE; anything else after WITH is a ClickHouse expression alias.
    private bool IsCteStart() =>
        core.Peek().Kind is TokenKind.Identifier or TokenKind.QuotedIdentifier && (core.IsPunct(core.Peek(1), '(') || (core.IsWord(core.Peek(1), "AS") && core.IsPunct(core.Peek(2), '(')));

    private static Statement AttachCtes(Statement body, List<CommonTableExpr> ctes, int start, int end) => body switch
    {
        SelectStatement s => s with { Ctes = ctes, Start = start, Length = Math.Max(end, s.End) - start },
        SetOperation o => o with { Left = AttachCtes(o.Left, ctes, start, end), Start = start, Length = Math.Max(end, o.End) - start },
        _ => body,
    };

    private CommonTableExpr ParseCte()
    {
        var nameToken = core.Peek();
        var start = nameToken.Start;
        var name = string.Empty;
        if (nameToken.Kind is TokenKind.Identifier or TokenKind.QuotedIdentifier)
        {
            core.Next();
            name = core.NameOf(nameToken);
        }
        else
        {
            core.ReportMissing("Expected CTE name", SqlMessageCodes.ExpectedCteName);
        }

        var columns = new List<string>();
        if (core.MatchPunct('('))
        {
            while (core.Peek().Kind is TokenKind.Identifier or TokenKind.QuotedIdentifier)
            {
                columns.Add(core.NameOf(core.Next()));
                if (!core.MatchPunct(','))
                {
                    break;
                }
            }

            core.Expect(')');
        }

        if (!core.Match("AS"))
        {
            core.ReportMissing("Expected AS", SqlMessageCodes.ExpectedKeyword, "AS");
        }

        core.Match("NOT");
        core.Match("MATERIALIZED");
        Statement query;
        if (core.MatchPunct('('))
        {
            query = ParseParenthesizedQuery();
        }
        else
        {
            core.ReportMissing("Expected '('", SqlMessageCodes.ExpectedChar, "(");
            query = new UnknownStatement(null, core.LastEnd, 0);
        }

        return new CommonTableExpr(name, columns, query, start, core.LastEnd - start);
    }

    private Statement ParseSetOperations()
    {
        var left = ParseQueryTerm();
        while (true)
        {
            var op = core.Peek();
            SetOperator kind;
            if (core.IsWord(op, "UNION"))
            {
                kind = SetOperator.Union;
            }
            else if (core.IsWord(op, "INTERSECT"))
            {
                kind = SetOperator.Intersect;
            }
            else if (core.IsWord(op, "EXCEPT"))
            {
                kind = SetOperator.Except;
            }
            else
            {
                return left;
            }

            core.Next();
            var all = core.Match("ALL");
            if (!all)
            {
                core.Match("DISTINCT");
            }

            var right = ParseQueryTerm();
            left = new SetOperation(kind, all, left, right, left.Start, Math.Max(core.LastEnd, right.End) - left.Start);
        }
    }

    private Statement ParseQueryTerm()
    {
        if (core.MatchPunct('('))
        {
            return ParseParenthesizedQuery();
        }

        if (core.IsWord(core.Peek(), "SELECT"))
        {
            return ParseSelect();
        }

        core.ReportMissing("Expected SELECT", SqlMessageCodes.ExpectedKeyword, "SELECT");
        return new UnknownStatement(null, core.LastEnd, 0);
    }

    // Informix SKIP n / FIRST n after SELECT; only when a count follows, so a column named first still parses.
    private bool IsRowCountClause(out bool isSkip)
    {
        isSkip = core.IsWord(core.Peek(), "SKIP");
        return (isSkip || core.IsWord(core.Peek(), "FIRST")) && core.Peek(1).Kind is TokenKind.NumberLiteral or TokenKind.Parameter;
    }

    private SelectStatement ParseSelect()
    {
        var start = core.Next().Start;
        Expression? top = null, skip = null;
        while (core.Dialect == DatabaseDialect.Informix && IsRowCountClause(out var isSkip))
        {
            core.Next();
            var count = _expressions.ParseOperand();
            if (isSkip)
            {
                skip = count;
            }
            else
            {
                top = count;
            }
        }

        var distinct = false;
        if (core.Match("DISTINCT") || (core.Dialect == DatabaseDialect.Informix && core.Match("UNIQUE")))
        {
            distinct = true;
            if (core.Match("ON") && core.MatchPunct('('))
            {
                core.SkipToCloseParen();
                core.Expect(')');
            }
        }
        else
        {
            core.Match("ALL");
        }

        while (core.Dialect == DatabaseDialect.MySql && (core.Match("SQL_CALC_FOUND_ROWS") || core.Match("SQL_NO_CACHE") || core.Match("SQL_SMALL_RESULT")
            || core.Match("SQL_BIG_RESULT") || core.Match("HIGH_PRIORITY") || core.Match("STRAIGHT_JOIN")))
        {
        }

        if (core.Dialect == DatabaseDialect.SqlServer && core.Match("TOP"))
        {
            top = _expressions.ParseOperand();
            core.Match("PERCENT");
            if (core.Match("WITH"))
            {
                core.Match("TIES");
            }
        }

        var items = ParseItems();
        if (core.Dialect != DatabaseDialect.MySql && core.Match("INTO"))
        {
            // SELECT ... INTO target: the new table is not looked up
            ParseNamedTable(allowCall: false, allowAlias: false);
        }

        var from = core.Match("FROM") ? ParseFrom() : null;
        var prewhere = core.Dialect == DatabaseDialect.ClickHouse && core.Match("PREWHERE") ? _expressions.ParseExpression() : null;
        var where = core.Match("WHERE") ? _expressions.ParseExpression() : null;
        if (prewhere is not null)
        {
            // PREWHERE filters like WHERE, so both are kept as one condition
            where = where is null ? prewhere : new BinaryExpr("AND", prewhere, where, prewhere.Start, where.End - prewhere.Start);
        }

        var groupBy = new List<Expression>();
        if (core.Match("GROUP"))
        {
            ExpectBy();
            groupBy.Add(_expressions.ParseExpression());
            while (core.MatchPunct(','))
            {
                groupBy.Add(_expressions.ParseExpression());
            }
        }

        var having = core.Match("HAVING") ? _expressions.ParseExpression() : null;
        if (core.Match("WINDOW"))
        {
            // named window definitions: WINDOW w AS (...), x AS (...)
            do
            {
                core.Next();
                core.Match("AS");
                if (core.MatchPunct('('))
                {
                    core.SkipToCloseParen();
                    core.Expect(')');
                }
            }
            while (core.MatchPunct(','));
        }

        var orderBy = new List<OrderItem>();
        if (core.Match("ORDER"))
        {
            ExpectBy();
            ParseOrderItems(orderBy);
        }

        Expression? limit = null, offset = skip;
        if (core.Match("LIMIT"))
        {
            limit = _expressions.ParseExpression();
            if (core.Match("OFFSET"))
            {
                offset = _expressions.ParseExpression();
            }
            else if (core.MatchPunct(','))
            {
                // MySQL: LIMIT offset, count
                offset = limit;
                limit = _expressions.ParseExpression();
            }
        }

        if (core.Dialect == DatabaseDialect.ClickHouse && core.Match("BY"))
        {
            // LIMIT n [OFFSET m] BY exprs [LIMIT n]: the per-group limit is not modeled, a following LIMIT is the row limit
            limit = null;
            offset = skip;
            do
            {
                _expressions.ParseExpression();
            }
            while (core.MatchPunct(','));

            if (core.Match("LIMIT"))
            {
                limit = _expressions.ParseExpression();
                if (core.Match("OFFSET"))
                {
                    offset = _expressions.ParseExpression();
                }
            }
        }

        if (core.Match("OFFSET"))
        {
            offset = _expressions.ParseExpression();
            if (!core.Match("ROWS"))
            {
                core.Match("ROW");
            }
        }

        if (core.Match("FETCH"))
        {
            // shortcut: the FETCH row count is dropped, only OFFSET is kept; upgrade if a feature needs the count
            if (!core.Match("FIRST"))
            {
                core.Match("NEXT");
            }

            _expressions.ParseOperand();
            if (!core.Match("ROWS"))
            {
                core.Match("ROW");
            }

            core.Match("ONLY");
        }

        SkipTrailingClauses();
        return new SelectStatement([], distinct, items, from, where, groupBy, having, orderBy, limit, offset, top,
            start, core.LastEnd - start);
    }

    // Clauses after the row limit that are not modeled: FOR UPDATE / FOR SHARE / FOR XML, LOCK IN SHARE MODE and OPTION (...).
    private void SkipTrailingClauses()
    {
        while (true)
        {
            if (core.IsWord(core.Peek(), "OPTION") && core.IsPunct(core.Peek(1), '('))
            {
                core.Next();
                core.Next();
                core.SkipToCloseParen();
                core.Expect(')');
            }
            else if (core.IsWord(core.Peek(), "FOR") || core.IsWord(core.Peek(), "LOCK")
                || (core.Dialect == DatabaseDialect.ClickHouse && (core.IsWord(core.Peek(), "SETTINGS") || core.IsWord(core.Peek(), "FORMAT"))))
            {
                core.Next();
                var depth = 0;
                while (!core.AtEnd)
                {
                    var token = core.Peek();
                    if (depth == 0 && (core.IsPunct(token, ')') || core.IsPunct(token, ';') || core.IsWord(token, "UNION") || core.IsWord(token, "INTERSECT")
                        || core.IsWord(token, "EXCEPT") || core.IsWord(token, "OPTION")))
                    {
                        break;
                    }

                    depth += core.IsPunct(token, '(') ? 1 : core.IsPunct(token, ')') ? -1 : 0;
                    core.Next();
                }
            }
            else
            {
                return;
            }
        }
    }

    private void ExpectBy()
    {
        if (!core.Match("BY"))
        {
            core.ReportMissing("Expected BY", SqlMessageCodes.ExpectedKeyword, "BY");
        }
    }

    private void ParseOrderItems(List<OrderItem> list)
    {
        do
        {
            var value = _expressions.ParseExpression();
            var descending = core.Match("DESC");
            if (!descending)
            {
                core.Match("ASC");
            }

            if (core.Match("NULLS") && !core.Match("FIRST"))
            {
                core.Match("LAST");
            }

            list.Add(new OrderItem(value, descending, value.Start, Math.Max(core.LastEnd, value.End) - value.Start));
        }
        while (core.MatchPunct(','));
    }

    private bool AtItemEnd()
    {
        var token = core.Peek();
        return token.Kind == TokenKind.EndOfFile || core.IsPunct(token, ')') || core.IsPunct(token, ';')
            || (token.Kind == TokenKind.Keyword && ExpressionParser.Boundary.Contains(core.TextOf(token))
                && !core.IsPunct(core.Peek(1), '('));
    }

    private List<SelectItem> ParseItems()
    {
        var items = new List<SelectItem>();
        while (true)
        {
            if (AtItemEnd())
            {
                core.ReportMissing("Expected select item", SqlMessageCodes.ExpectedSelectItem);
                return items;
            }

            var value = _expressions.ParseExpression();
            var alias = ParseAlias(allowStringAfterAs: true);
            items.Add(new SelectItem(value, alias, value.Start, Math.Max(core.LastEnd, value.End) - value.Start));
            if (!core.MatchPunct(','))
            {
                return items;
            }
        }
    }

    /// <summary>Reads <c>[AS] alias</c>; a bare alias must be an identifier so clause keywords are never taken.</summary>
    internal string? ParseAlias(bool allowStringAfterAs)
    {
        var token = core.Peek();
        if (core.Match("AS"))
        {
            token = core.Peek();
            var ok = token.Kind is TokenKind.Identifier or TokenKind.QuotedIdentifier
                || (allowStringAfterAs && token.Kind == TokenKind.StringLiteral)
                || (token.Kind == TokenKind.Keyword && !ExpressionParser.Boundary.Contains(core.TextOf(token)));
            if (!ok)
            {
                core.ReportMissing("Expected alias", SqlMessageCodes.ExpectedAlias);
                return null;
            }
        }
        else if (token.Kind is not (TokenKind.Identifier or TokenKind.QuotedIdentifier))
        {
            return null;
        }

        core.Next();
        var text = core.NameOf(token);
        return token.Kind == TokenKind.StringLiteral && text.Length >= 2 ? text[1..^1] : text;
    }

    /// <summary>Parses a table source with its joins.</summary>
    /// <returns>The source node.</returns>
    public TableSource ParseFrom() => ContinueJoins(ParsePrimarySource());

    /// <summary>Parses the joins that follow an already parsed source.</summary>
    /// <param name="left">The first source.</param>
    /// <returns><paramref name="left"/> itself when no join follows, otherwise the join tree.</returns>
    public TableSource ContinueJoins(TableSource left)
    {
        while (true)
        {
            if (core.Dialect == DatabaseDialect.ClickHouse && ParseArrayJoin(left) is { } arrayJoin)
            {
                left = arrayJoin;
                continue;
            }

            var kind = PeekJoin(out var tokens);
            if (kind is null)
            {
                return left;
            }

            for (var i = 0; i < tokens; i++)
            {
                core.Next();
            }

            var right = ParsePrimarySource();
            Expression? on = null;
            if (core.Match("ON"))
            {
                on = _expressions.ParseExpression();
            }
            else if (core.Match("USING") && core.MatchPunct('('))
            {
                core.SkipToCloseParen();
                core.Expect(')');
            }

            left = new JoinSource(left, kind.Value, right, on, left.Start, Math.Max(core.LastEnd, right.End) - left.Start);
        }
    }

    // ClickHouse [LEFT] ARRAY JOIN expr [AS alias], ...: joined as an opaque table (shortcut: the array columns are not analyzed).
    private JoinSource? ParseArrayJoin(TableSource left)
    {
        var count = core.IsWord(core.Peek(), "LEFT") ? 1 : 0;
        if (!core.IsWord(core.Peek(count), "ARRAY") || !core.IsWord(core.Peek(count + 1), "JOIN"))
        {
            return null;
        }

        var start = core.Peek().Start;
        for (var i = 0; i < count + 2; i++)
        {
            core.Next();
        }

        do
        {
            _expressions.ParseExpression();
            ParseAlias(allowStringAfterAs: false);
        }
        while (core.MatchPunct(','));
        var right = new TableRef(null, "arrayJoin", null, start, core.LastEnd - start, true);
        return new JoinSource(left, count == 1 ? JoinKind.Left : JoinKind.Cross, right, null, left.Start, core.LastEnd - left.Start);
    }

    /// <summary>Recognizes the tokens that introduce the next join, up to and including <c>JOIN</c> or the comma.</summary>
    private JoinKind? PeekJoin(out int tokens)
    {
        tokens = 1;
        if (core.IsPunct(core.Peek(), ','))
        {
            return JoinKind.Comma;
        }

        if (core.IsWord(core.Peek(), "STRAIGHT_JOIN"))
        {
            return JoinKind.Inner;
        }

        // T-SQL: CROSS APPLY and OUTER APPLY
        if (core.Dialect == DatabaseDialect.SqlServer && core.IsWord(core.Peek(1), "APPLY"))
        {
            if (core.IsWord(core.Peek(), "CROSS"))
            {
                tokens = 2;
                return JoinKind.Cross;
            }

            if (core.IsWord(core.Peek(), "OUTER"))
            {
                tokens = 2;
                return JoinKind.Left;
            }
        }

        var count = 0;
        if (core.IsWord(core.Peek(count), "NATURAL"))
        {
            count++;
        }

        var kind = JoinKind.Inner;
        var word = core.Peek(count);
        foreach (var (name, joinKind) in (ReadOnlySpan<(string, JoinKind)>)
                 [("INNER", JoinKind.Inner), ("LEFT", JoinKind.Left), ("RIGHT", JoinKind.Right), ("FULL", JoinKind.Full), ("CROSS", JoinKind.Cross)])
        {
            if (core.IsWord(word, name))
            {
                kind = joinKind;
                count++;
                if (core.IsWord(core.Peek(count), "OUTER"))
                {
                    count++;
                }

                break;
            }
        }

        if (!core.IsWord(core.Peek(count), "JOIN"))
        {
            return null;
        }

        tokens = count + 1;
        return kind;
    }

    private TableSource ParsePrimarySource()
    {
        if (core.IsWord(core.Peek(), "LATERAL") && (core.IsPunct(core.Peek(1), '(') || core.Peek(1).Kind is TokenKind.Identifier or TokenKind.QuotedIdentifier))
        {
            core.Next();
        }

        var first = core.Peek();
        if (core.MatchPunct('('))
        {
            var next = core.Peek();
            if (core.IsWord(next, "SELECT") || core.IsWord(next, "WITH") || core.IsPunct(next, '('))
            {
                var query = ParseParenthesizedQuery();
                var subAlias = ParseAlias(allowStringAfterAs: false);
                return new SubquerySource(query, subAlias, first.Start, core.LastEnd - first.Start);
            }

            var inner = ParseFrom();
            core.Expect(')');
            return inner;
        }

        return ParseNamedTable(allowCall: true, allowAlias: true);
    }

    // T-SQL WITH (NOLOCK, ...), SQLite INDEXED BY name / NOT INDEXED: not modeled.
    private void SkipTableHint()
    {
        if (core.Dialect == DatabaseDialect.SqlServer && core.IsWord(core.Peek(), "WITH") && core.IsPunct(core.Peek(1), '('))
        {
            core.Next();
            core.Next();
            core.SkipToCloseParen();
            core.Expect(')');
        }
        else if (core.Dialect == DatabaseDialect.Sqlite && core.IsWord(core.Peek(), "INDEXED") && core.IsWord(core.Peek(1), "BY"))
        {
            core.Next();
            core.Next();
            core.Next();
        }
        else if (core.Dialect == DatabaseDialect.Sqlite && core.IsWord(core.Peek(), "NOT") && core.IsWord(core.Peek(1), "INDEXED"))
        {
            core.Next();
            core.Next();
        }
    }

    /// <summary>Parses <c>[schema.]name [[AS] alias]</c>; the name is empty (with a diagnostic) when missing.</summary>
    /// <param name="allowCall">Whether a following parenthesized list is a table function call to skip.</param>
    /// <param name="allowAlias">Whether an alias may follow.</param>
    /// <returns>The table reference.</returns>
    public TableRef ParseNamedTable(bool allowCall, bool allowAlias)
    {
        var first = core.Peek();
        var parts = new List<string>();
        var opaque = false;
        while (true)
        {
            var token = core.Peek();
            if (token.Kind is TokenKind.Identifier or TokenKind.QuotedIdentifier
                || (token.Kind == TokenKind.Keyword && !ExpressionParser.Boundary.Contains(core.TextOf(token))))
            {
                core.Next();
                parts.Add(core.NameOf(token));
            }
            else if (token.Kind == TokenKind.Parameter && parts.Count == 0 && core.Dialect == DatabaseDialect.SqlServer)
            {
                // a T-SQL table variable
                core.Next();
                parts.Add(core.NameOf(token));
                opaque = true;
            }
            else
            {
                if (parts.Count == 0)
                {
                    core.ReportMissing("Expected table name", SqlMessageCodes.ExpectedTableName);
                }
                else
                {
                    core.ReportMissing("Expected name after '.'", SqlMessageCodes.ExpectedNameAfterDot);
                };
                parts.Add(string.Empty);
                break;
            }

            if (!core.MatchPunct('.'))
            {
                break;
            }
        }

        if (allowCall && parts[^1].Length > 0 && core.IsPunct(core.Peek(), '('))
        {
            // table-valued function call: arguments are not analyzed
            core.Next();
            core.SkipToCloseParen();
            core.Expect(')');
            opaque = true;
        }

        if (allowAlias && core.Dialect == DatabaseDialect.ClickHouse && parts[^1].Length > 0)
        {
            core.Match("FINAL");
        }

        var sqliteIndexHint = core.Dialect == DatabaseDialect.Sqlite && core.IsWord(core.Peek(), "INDEXED") && core.IsWord(core.Peek(1), "BY");
        var alias = allowAlias && parts[^1].Length > 0 && !sqliteIndexHint ? ParseAlias(allowStringAfterAs: false) : null;
        if (alias is not null && core.IsPunct(core.Peek(), '('))
        {
            // column alias list: generate_series(1, 3) AS g(i)
            core.Next();
            core.SkipToCloseParen();
            core.Expect(')');
        }

        if (allowAlias && core.Dialect == DatabaseDialect.ClickHouse && parts[^1].Length > 0)
        {
            core.Match("FINAL");
        }

        if (allowAlias)
        {
            SkipTableHint();
        }

        var start = parts.Count == 1 && parts[0].Length == 0 ? core.LastEnd : first.Start;
        return new TableRef(parts.Count > 1 ? parts[^2] : null, parts[^1], alias, start, core.LastEnd - start, opaque);
    }
}
