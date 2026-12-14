using System.Text;
using Squill.Core;
using Squill.Core.Design;
using Squill.Data;
using Squill.Presentation.Explorer;
using Squill.Sql;
using Squill.Sql.Data;
using Squill.Sql.Ddl;
using Squill.Sql.Lexing;

namespace Squill.Presentation.Dump;

/// <summary>What <see cref="SchemaDumpWriter"/> writes.</summary>
public sealed record DumpOptions
{
    /// <summary>Gets the base tables to dump; <see langword="null"/> means every base table of the snapshot.</summary>
    public IReadOnlyList<TableInfo>? Tables { get; init; }

    /// <summary>Gets a value indicating whether the rows are written as <c>INSERT</c> statements.</summary>
    public bool IncludeData { get; init; }

    /// <summary>Gets a value indicating whether every view of the snapshot is written, from its stored definition.</summary>
    public bool IncludeViews { get; init; } = true;

    /// <summary>Gets a value indicating whether every function and procedure of the snapshot is written, from its stored definition.</summary>
    public bool IncludeRoutines { get; init; } = true;

    /// <summary>Gets a value indicating whether <c>DROP TABLE IF EXISTS</c> and <c>DROP VIEW IF EXISTS</c> statements come first.</summary>
    public bool DropIfExists { get; init; }

    /// <summary>Gets the most rows written per table; <see langword="null"/> means all.</summary>
    public long? MaxRowsPerTable { get; init; }
}

/// <summary>
/// Writes the DDL of a schema, and optionally its data, as a SQL script. The script is portable within the engine it was made from only.
/// </summary>
public static class SchemaDumpWriter
{
    private static readonly HashSet<string> OpaqueTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "geometry", "geography", "hierarchyid", "point", "linestring", "polygon", "multipoint", "multilinestring", "multipolygon",
        "geometrycollection", "sdo_geometry", "line", "lseg", "box", "path", "circle",
    };

    /// <summary>Dumps to a file; the file is replaced only when the dump succeeds, and no partial file is left on cancellation or failure.</summary>
    /// <param name="path">The destination, written as UTF-8.</param>
    /// <param name="connection">Reads the rows and tells the server version.</param>
    /// <param name="dialect">The engine of the connection.</param>
    /// <param name="schema">The snapshot that lists the objects to write.</param>
    /// <param name="options">What to write.</param>
    /// <param name="progress">Receives the name of each table when its turn starts.</param>
    /// <param name="ct">Cancels the dump.</param>
    /// <returns>A task that completes when the file is in place.</returns>
    /// <exception cref="NotSupportedException">The engine has no <c>CREATE TABLE</c> generator yet.</exception>
    public static async Task WriteAsync(
        string path, IDatabaseConnection connection, DatabaseDialect dialect, SchemaSnapshot schema, DumpOptions options, IProgress<string>? progress, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16, FileOptions.Asynchronous);
            await using (file.ConfigureAwait(false))
            {
                var writer = new StreamWriter(file, new UTF8Encoding(false), 1 << 16);
                await using (writer.ConfigureAwait(false))
                    await WriteAsync(writer, connection, dialect, schema, options, progress, ct).ConfigureAwait(false);
            }

            File.Move(temp, path, overwrite: true);
        }
        catch
        {
            File.Delete(temp);
            throw;
        }
    }

    /// <summary>Dumps to a writer.</summary>
    /// <param name="output">Receives the script.</param>
    /// <param name="connection">Reads the rows and tells the server version.</param>
    /// <param name="dialect">The engine of the connection.</param>
    /// <param name="schema">The snapshot that lists the objects to write.</param>
    /// <param name="options">What to write.</param>
    /// <param name="progress">Receives the name of each table when its turn starts.</param>
    /// <param name="ct">Cancels the dump.</param>
    /// <returns>A task that completes when everything is written.</returns>
    /// <exception cref="NotSupportedException">The engine has no <c>CREATE TABLE</c> generator yet.</exception>
    public static async Task WriteAsync(
        TextWriter output, IDatabaseConnection connection, DatabaseDialect dialect, SchemaSnapshot schema, DumpOptions options, IProgress<string>? progress, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(options);
        if (!DdlGenerators.CanDesign(dialect))
            throw new NotSupportedException($"{dialect} has no CREATE TABLE generator yet.");

        var selected = (options.Tables ?? schema.Tables).Where(t => t.Kind == TableKind.Table).ToList();
        var order = TableDropPlan.Build(selected, schema).Order; // children first
        var generator = DdlGenerators.For(dialect);
        // On MySQL the schema is the database: a script qualified with it cannot be restored into another database, so the dumped database's own names are written bare.
        var bare = dialect == DatabaseDialect.MySql ? schema.DefaultSchema : null;
        var skipped = selected.ToDictionary(t => t, t => t.Columns.Where(IsSkipped).Select(c => c.Name).ToList());

        await Put(output, $"-- SQuilL dump of {dialect} {connection.ServerVersion}\n-- Portable within {dialect} only.\n" + (bare is null ? "" : "-- Names are not qualified: the script restores into the database it is run on.\n"), ct).ConfigureAwait(false);
        foreach (var (t, names) in skipped.Where(p => p.Value.Count > 0))
            await Put(output, $"-- Skipped columns of {t.Name} (generated or without a literal form): {string.Join(", ", names)}\n", ct).ConfigureAwait(false);
        await Put(output, "\n", ct).ConfigureAwait(false);

        var views = options.IncludeViews
            ? schema.Tables.Where(t => t.Kind != TableKind.Table).OrderBy(t => t.Schema, StringComparer.OrdinalIgnoreCase).ThenBy(t => t.Name, StringComparer.OrdinalIgnoreCase).ToList()
            : [];

        if (options.DropIfExists)
        {
            foreach (var v in views.AsEnumerable().Reverse())
                await Put(output, $"DROP {(v.Kind == TableKind.MaterializedView ? "MATERIALIZED VIEW" : "VIEW")} IF EXISTS {SqlQuoting.QualifiedName(Bare(v.Schema, bare), v.Name, dialect)};\n", ct).ConfigureAwait(false);
            foreach (var t in order)
                await Put(output, $"DROP TABLE IF EXISTS {SqlQuoting.QualifiedName(Bare(t.Schema, bare), t.Name, dialect)};\n", ct).ConfigureAwait(false);
            await Put(output, "\n", ct).ConfigureAwait(false);
        }

        // Parents first. A foreign key to a selected table that does not exist yet (a cycle) is added afterwards; SQLite cannot ADD CONSTRAINT but accepts forward references.
        var created = new HashSet<TableInfo>();
        var late = new List<(TableDesign Without, TableDesign Full)>();
        foreach (var t in Enumerable.Reverse(order))
        {
            ct.ThrowIfCancellationRequested();
            var design = TableDesign.FromTable(t);
            if (dialect != DatabaseDialect.Sqlite)
            {
                var deferred = design.ForeignKeys.Where(f => selected.Any(o => o != t && !created.Contains(o) && Same(o, f.ReferencedSchema ?? t.Schema, f.ReferencedTable))).ToList();
                if (deferred.Count > 0)
                {
                    var without = design with { ForeignKeys = [.. design.ForeignKeys.Except(deferred)] };
                    late.Add((without, design with { ForeignKeys = [.. design.ForeignKeys.Select(f => f with { OriginalName = null })] }));
                    design = without;
                }
            }

            await Put(output, DdlGenerators.ToScript(generator.CreateTable(BareDesign(design, bare))) + "\n\n", ct).ConfigureAwait(false);
            created.Add(t);
        }

        foreach (var (without, full) in late)
            await Put(output, DdlGenerators.ToScript(generator.Alter(BareDesign(without, bare), BareDesign(full, bare))) + "\n", ct).ConfigureAwait(false);

        if (options.IncludeData)
        {
            foreach (var t in Enumerable.Reverse(order))
            {
                progress?.Report(t.Name);
                await WriteRowsAsync(output, connection, dialect, t, bare, options.MaxRowsPerTable, ct).ConfigureAwait(false);
            }
        }

        if (views.Count > 0)
            await Put(output, "\n-- Views are written in name order; dependencies between views are not sorted.\n", ct).ConfigureAwait(false);
        foreach (var v in views)
            await WriteDefinitionAsync(output, DefinitionScript.View(dialect, v with { Schema = Bare(v.Schema, bare), Definition = StripQualifier(v.Definition, bare) }), $"view {v.Name}", ct).ConfigureAwait(false);

        if (options.IncludeRoutines)
            foreach (var r in schema.Routines.OrderBy(r => r.Schema, StringComparer.OrdinalIgnoreCase).ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase))
                await WriteDefinitionAsync(output, DefinitionScript.Routine(dialect, r), $"routine {r.Name}", ct).ConfigureAwait(false);
    }

    private static string? Bare(string? schema, string? bare) => bare is not null && string.Equals(schema, bare, StringComparison.OrdinalIgnoreCase) ? null : schema;

    // MySQL stores view bodies with every reference qualified by the source database; drop it so the restored view reads its own database.
    private static string? StripQualifier(string? body, string? bare)
    {
        if (body is null || bare is null)
            return body;
        var tokens = SqlTokenizers.For(DatabaseDialect.MySql).Tokenize(body);
        var sb = new StringBuilder(body.Length);
        for (var i = 0; i < tokens.Count; i++)
        {
            var t = tokens[i];
            var name = t.Kind switch
            {
                TokenKind.Identifier => t.Text(body),
                TokenKind.QuotedIdentifier => t.Text(body).Trim('`'),
                _ => null,
            };
            if (name is not null && string.Equals(name, bare, StringComparison.OrdinalIgnoreCase)
                && i + 1 < tokens.Count && tokens[i + 1].Kind == TokenKind.Punctuation && tokens[i + 1].Text(body) == ".")
            {
                i++;
                continue;
            }
            sb.Append(body, t.Start, t.Length);
        }

        return sb.ToString();
    }

    private static TableDesign BareDesign(TableDesign d, string? bare) => bare is null ? d : d with
    {
        Schema = Bare(d.Schema, bare),
        ForeignKeys = [.. d.ForeignKeys.Select(f => f with { ReferencedSchema = Bare(f.ReferencedSchema, bare) })],
    };

    private static Task Put(TextWriter output, string text, CancellationToken ct) => output.WriteAsync(text.AsMemory(), ct);

    private static bool Same(TableInfo t, string? schema, string name) =>
        string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase) && string.Equals(t.Schema, schema, StringComparison.OrdinalIgnoreCase);

    private static bool IsSkipped(ColumnDefinition c) =>
        c.IsGenerated || c.DataType.Contains("[]", StringComparison.Ordinal) || c.DataType.StartsWith('_') || c.DataType.Contains("array", StringComparison.OrdinalIgnoreCase)
        || c.DataType.Contains("geometry", StringComparison.OrdinalIgnoreCase) || c.DataType.Contains("geography", StringComparison.OrdinalIgnoreCase)
        || OpaqueTypes.Contains(c.DataType);

    private static async Task WriteDefinitionAsync(TextWriter output, string? script, string what, CancellationToken ct)
    {
        if (script is null)
            await Put(output, $"\n-- The definition of {what} is not available.\n", ct).ConfigureAwait(false);
        else
            await Put(output, "\n" + script.TrimEnd().TrimEnd(';') + ";\n", ct).ConfigureAwait(false);
    }

    private static async Task WriteRowsAsync(TextWriter output, IDatabaseConnection connection, DatabaseDialect dialect, TableInfo table, string? bare, long? max, CancellationToken ct)
    {
        var columns = table.Columns.Where(c => !IsSkipped(c)).ToList();
        if (columns.Count == 0 || max <= 0)
            return;
        var name = SqlQuoting.QualifiedName(Bare(table.Schema, bare), table.Name, dialect);
        var list = string.Join(", ", columns.Select(c => SqlQuoting.Quote(c.Name, dialect)));
        var keys = table.Columns.Where(c => c.IsPrimaryKey).Select(c => SqlQuoting.Quote(c.Name, dialect)).ToList();
        var sql = $"SELECT {list} FROM {name}" + (keys.Count > 0 ? $" ORDER BY {string.Join(", ", keys)}" : "");
        // Oracle and Informix have no multi-row VALUES.
        var batchSize = dialect is DatabaseDialect.Oracle or DatabaseDialect.Informix ? 1 : DataSyncScriptBuilder.InsertBatchSize;
        var identity = dialect == DatabaseDialect.SqlServer && columns.Any(c => c.IsAutoIncrement);
        var written = 0L;
        await using var reader = await connection.ExecuteAsync(sql, [], ct).ConfigureAwait(false);
        while (max is null || written < max)
        {
            var take = (int)Math.Min(batchSize, max is null ? int.MaxValue : max.Value - written);
            if (await reader.ReadBatchAsync(take, ct).ConfigureAwait(false) is not { Length: > 0 } rows)
                break;
            if (written == 0)
                await Put(output, $"\n-- Data of {table.Name}\n" + (identity ? $"SET IDENTITY_INSERT {name} ON;" + "\n" : ""), ct).ConfigureAwait(false);
            for (var i = 0; i < rows.Length; i += batchSize)
            {
                var chunk = rows.Skip(i).Take(batchSize).Select(r => "(" + string.Join(", ", r.Select(v => DataSyncScriptBuilder.Literal(v, dialect))) + ")");
                await Put(output, $"INSERT INTO {name} ({list}) VALUES {string.Join(", ", chunk)};\n", ct).ConfigureAwait(false);
            }

            written += rows.Length;
        }

        if (identity && written > 0)
            await Put(output, $"SET IDENTITY_INSERT {name} OFF;" + "\n", ct).ConfigureAwait(false);
    }
}
