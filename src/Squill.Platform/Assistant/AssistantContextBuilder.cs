using System.Text;
using System.Text.RegularExpressions;
using Squill.Core;

namespace Squill.Platform.Assistant;

/// <summary>What the user asks the assistant and which optional data they allowed for this request.</summary>
/// <param name="Instruction">The user's question or instruction.</param>
/// <param name="Dialect">SQL dialect or engine name, for example <c>PostgreSQL</c>.</param>
/// <param name="EngineVersion">Engine version text, or an empty string.</param>
/// <param name="Sql">The SQL of the editor statement, or an empty string.</param>
/// <param name="ReferencedTables">Tables of the editor statement, as <c>name</c> or <c>schema.name</c>.</param>
/// <param name="Schema">The schema snapshot of the connection.</param>
/// <param name="Environment">Environment of the connection; production adds a warning to the preview.</param>
/// <param name="RedactLiterals">Replace string literals of <paramref name="Sql"/> by <c>'?'</c>.</param>
/// <param name="SampleColumns">Column names of the current result, or <see langword="null"/> when the user did not tick sample rows for this request.</param>
/// <param name="SampleRows">Rows of the current result; only used when <see cref="AssistantSettings.SendSampleRows"/> is on and <paramref name="SampleColumns"/> is set.</param>
public sealed record AssistantContextInput(
    string Instruction,
    string Dialect,
    string EngineVersion,
    string Sql,
    IReadOnlyList<string> ReferencedTables,
    SchemaSnapshot Schema,
    ConnectionEnvironment Environment,
    bool RedactLiterals,
    IReadOnlyList<string>? SampleColumns = null,
    IReadOnlyList<IReadOnlyList<string?>>? SampleRows = null);

/// <summary>Which part of the request a <see cref="AssistantPayloadPart"/> is.</summary>
public enum AssistantPayloadPartKind
{
    /// <summary>The system prompt.</summary>
    System,

    /// <summary>An earlier message of the conversation.</summary>
    History,

    /// <summary>The database line of the last message.</summary>
    Database,

    /// <summary>The table definitions of the last message.</summary>
    Schema,

    /// <summary>The current SQL of the last message.</summary>
    Sql,

    /// <summary>The sample rows of the last message.</summary>
    SampleRows,

    /// <summary>The user's request in the last message.</summary>
    Request,
}

/// <summary>One readable piece of the request; the pieces after the history concatenate to the last message exactly.</summary>
/// <param name="Kind">What the piece is.</param>
/// <param name="Text">The piece as sent.</param>
/// <param name="Count">Tables for <see cref="AssistantPayloadPartKind.Schema"/>, rows for <see cref="AssistantPayloadPartKind.SampleRows"/>, 0 otherwise.</param>
public sealed record AssistantPayloadPart(AssistantPayloadPartKind Kind, string Text, int Count);

/// <summary>The exact request that will be sent, shown to the user before anything leaves the machine.</summary>
public sealed class AssistantPayloadPreview
{
    internal AssistantPayloadPreview(AssistantRequest request, AssistantSettings settings, string baseUrl, string? warning, IReadOnlyList<AssistantPayloadPart> parts)
    {
        Request = request;
        Settings = settings;
        BaseUrl = baseUrl;
        Warning = warning;
        Parts = parts;
        if (settings.IsCli)
        {
            Text = AssistantCliPrompt.Format(request);
            CommandLine = AssistantCliInvocation.TryDescribe(settings);
        }
        else
        {
            Text = request.System + "\n\n" + string.Join("\n\n", request.Messages.Select(m => m.Content));
        }
    }

    /// <summary>Gets the program and arguments a CLI provider will run, for display; <see langword="null"/> for HTTP providers or when the command cannot be resolved.</summary>
    public string? CommandLine { get; }

    /// <summary>Gets the request the provider will receive, as the same object.</summary>
    public AssistantRequest Request { get; }

    /// <summary>Gets the settings (provider, model) the request goes out with.</summary>
    public AssistantSettings Settings { get; }

    /// <summary>Gets the base URL the request is sent to.</summary>
    public string BaseUrl { get; }

    /// <summary>Gets a warning line for production connections, or <see langword="null"/>.</summary>
    public string? Warning { get; }

    /// <summary>Gets the request split into readable parts, in the order they are sent.</summary>
    public IReadOnlyList<AssistantPayloadPart> Parts { get; }

    /// <summary>Gets the readable text of the system and user messages; for a CLI provider, exactly what is written to its standard input.</summary>
    public string Text { get; }

    /// <summary>Gets the size of <see cref="Text"/> in characters.</summary>
    public int Characters => Text.Length;

    /// <summary>Gets the estimated token count (characters / 4, rounded up).</summary>
    public int EstimatedTokens => (Characters + 3) / 4;

    /// <summary>Sends the previewed request; the only place a request is sent.</summary>
    /// <param name="provider">The provider.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The provider reply.</returns>
    /// <exception cref="AssistantException">The call failed.</exception>
    public Task<AssistantReply> ConfirmAndSend(IAssistantProvider provider, CancellationToken ct) =>
        provider.CompleteAsync(Request, ct);
}

/// <summary>Builds the schema context sent to the assistant: structure only, never data unless the user allowed it.</summary>
public static partial class AssistantContextBuilder
{
    private const int MaxSampleRows = 5;
    private const int MaxValueChars = 100;

    /// <summary>Builds the payload preview.</summary>
    /// <param name="input">The user request and the allowed options.</param>
    /// <param name="settings">Assistant settings.</param>
    /// <param name="history">Earlier messages of the conversation, sent before the new one; <see langword="null"/> for none.</param>
    /// <returns>The preview holding the exact request.</returns>
    public static AssistantPayloadPreview Build(AssistantContextInput input, AssistantSettings settings, IReadOnlyList<AssistantMessage>? history = null)
    {
        var sb = new StringBuilder();
        List<AssistantPayloadPart> parts = [];
        var start = 0;
        void Mark(AssistantPayloadPartKind kind, int count = 0)
        {
            parts.Add(new(kind, sb.ToString(start, sb.Length - start), count));
            start = sb.Length;
        }

        sb.Append("Database: ").Append(input.Dialect);
        if (input.EngineVersion.Length > 0)
        {
            sb.Append(' ').Append(input.EngineVersion);
        }

        Mark(AssistantPayloadPartKind.Database);
        sb.Append("\n\nSchema:\n");
        var tables = SelectTables(input, settings.MaxSchemaTables);
        foreach (var table in tables)
        {
            AppendTable(sb, table);
        }

        Mark(AssistantPayloadPartKind.Schema, tables.Count);

        if (input.Sql.Length > 0)
        {
            sb.Append("\nCurrent SQL:\n").Append(input.RedactLiterals ? Redact(input.Sql) : input.Sql).Append('\n');
            Mark(AssistantPayloadPartKind.Sql);
        }

        if (settings.SendSampleRows && input.SampleColumns is { Count: > 0 } cols && input.SampleRows is { } rows)
        {
            sb.Append("\nSample rows (").Append(string.Join(", ", cols)).Append("):\n");
            var taken = rows.Take(MaxSampleRows).ToList();
            foreach (var row in taken)
            {
                sb.AppendJoin(" | ", row.Select(Cap)).Append('\n');
            }

            Mark(AssistantPayloadPartKind.SampleRows, taken.Count);
        }

        sb.Append("\nRequest:\n").Append(input.Instruction);
        Mark(AssistantPayloadPartKind.Request);

        const string system = "You are a SQL assistant. Use only the schema given; never invent tables or columns.";
        var request = new AssistantRequest(system, [.. history ?? [], new("user", sb.ToString())]);
        var warning = input.Environment == ConnectionEnvironment.Production
            ? "Warning: this is a Production connection. Review the text below before sending it."
            : null;
        List<AssistantPayloadPart> all = [new(AssistantPayloadPartKind.System, system, 0)];
        all.AddRange((history ?? []).Select(m => new AssistantPayloadPart(AssistantPayloadPartKind.History, m.Content, 1)));
        all.AddRange(parts);
        return new(request, settings, settings.EffectiveBaseUrl, warning, all);
    }

    /// <summary>Replaces every string literal of a SQL text by <c>'?'</c>.</summary>
    /// <param name="sql">The SQL text.</param>
    /// <returns>The redacted text.</returns>
    public static string Redact(string sql) => LiteralRegex().Replace(sql, "'?'");

    private static string Cap(string? v) =>
        v is null ? "NULL" : v.Length <= MaxValueChars ? v : v[..MaxValueChars];

    private static List<TableInfo> SelectTables(AssistantContextInput input, int max)
    {
        var chosen = new List<TableInfo>();
        void Add(TableInfo? t)
        {
            if (t is not null && !chosen.Contains(t))
            {
                chosen.Add(t);
            }
        }

        foreach (var name in input.ReferencedTables)
        {
            var dot = name.LastIndexOf('.');
            Add(input.Schema.FindTable(dot < 0 ? null : name[..dot], name[(dot + 1)..]));
        }

        var referenced = chosen.ToList();
        foreach (var t in referenced)
        {
            foreach (var fk in t.ForeignKeys)
            {
                Add(input.Schema.FindTable(fk.ReferencedSchema, fk.ReferencedTable));
            }

            foreach (var other in input.Schema.Tables.Where(o => o.ForeignKeys.Any(fk =>
                string.Equals(fk.ReferencedTable, t.Name, StringComparison.OrdinalIgnoreCase))))
            {
                Add(other);
            }
        }

        foreach (var t in input.Schema.Tables.OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase))
        {
            if (chosen.Count >= max)
            {
                break;
            }

            Add(t);
        }

        return chosen;
    }

    private static void AppendTable(StringBuilder sb, TableInfo t)
    {
        var name = t.Schema is null ? t.Name : t.Schema + "." + t.Name;
        sb.Append(t.Kind.IsViewLike() ? "-- view\n" : string.Empty).Append("CREATE TABLE ").Append(name).Append(" (\n");
        var lines = t.Columns.Select(c => $"  {c.Name} {c.DataType}{(c.IsNullable ? string.Empty : " NOT NULL")}{(c.IsPrimaryKey ? " PRIMARY KEY" : string.Empty)}")
            .Concat(t.ForeignKeys.Select(fk => $"  FOREIGN KEY ({string.Join(", ", fk.Columns)}) REFERENCES {fk.ReferencedTable} ({string.Join(", ", fk.ReferencedColumns)})"));
        sb.AppendJoin(",\n", lines).Append("\n);\n");
    }

    [GeneratedRegex("'(?:[^']|'')*'")]
    private static partial Regex LiteralRegex();
}
