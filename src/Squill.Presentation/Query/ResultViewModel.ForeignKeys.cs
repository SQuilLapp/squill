using CommunityToolkit.Mvvm.Input;
using Squill.Core;
using Squill.Presentation.Localization;
using Squill.Presentation.Results;
using Squill.Sql.Ddl;
using Squill.Sql.Editing;

namespace Squill.Presentation.Query;

/// <summary>A query the user asked for by following a foreign key from a grid cell.</summary>
/// <param name="Sql">The <c>SELECT</c>, with <c>:p1</c>, <c>:p2</c>... where the key values go.</param>
/// <param name="Values">The key values, bound as parameters and not shown in a prompt.</param>
public sealed record FollowRequest(string Sql, IReadOnlyList<ParameterValue> Values);

/// <summary>A foreign key of another table that points to the source table of a result.</summary>
/// <param name="Child">The table that holds the foreign key.</param>
/// <param name="Key">The foreign key.</param>
public sealed record ReferencingKey(TableInfo Child, ForeignKeyInfo Key);

/// <summary>A command argument: a row of the grid and the key to follow from it.</summary>
/// <param name="Row">The row index in <see cref="ResultViewModel.DisplayGrid"/>.</param>
/// <param name="Key">The foreign key, read from the source table (referenced row) or from <paramref name="Child"/> (referencing rows).</param>
/// <param name="Child">The table that holds <paramref name="Key"/> when the referencing rows are wanted, otherwise <see langword="null"/>.</param>
public sealed record KeyJump(int Row, ForeignKeyInfo Key, TableInfo? Child = null);

public sealed partial class ResultViewModel
{
    private SourceMapping? _source;
    private SchemaSnapshot _schema = SchemaSnapshot.Empty;
    private readonly Dictionary<int, (ForeignKeyInfo Key, int[] Ordinals)[]> _followable = [];
    private static readonly IReadOnlySet<int> EmptyColumns = new HashSet<int>();

    /// <summary>Raised by <see cref="OpenReferencedRowCommand"/> and <see cref="OpenReferencingRowsCommand"/>; the workspace opens a query tab and runs the request.</summary>
    public event Action<FollowRequest>? FollowRequested;

    internal void SetSource(SourceMapping? source, SchemaSnapshot schema)
    {
        _source = source;
        _schema = schema;
        BuildFollowable();
        OnPropertyChanged(nameof(HasSource));
        OnPropertyChanged(nameof(NavigableColumns));
    }

    // Per result column, the keys that can be followed at all and the result ordinals they read; built once so the per-cell test does no lookup by name.
    private void BuildFollowable()
    {
        _followable.Clear();
        if (_source is null)
        {
            NavigableColumns = EmptyColumns;
            return;
        }

        var columns = new HashSet<int>();
        foreach (var key in _source.Table.ForeignKeys)
        {
            if (key.Columns.Count != key.ReferencedColumns.Count
                || _schema.FindTable(key.ReferencedSchema, key.ReferencedTable) is null)
                continue;
            var ordinals = key.Columns.Select(OrdinalOf).ToArray();
            if (ordinals.Any(o => o < 0))
                continue;
            foreach (var column in ordinals)
            {
                _followable.TryGetValue(column, out var list);
                _followable[column] = [.. list ?? [], (key, ordinals)];
                columns.Add(column);
            }
        }

        NavigableColumns = columns;
    }

    /// <summary>Gets or sets the aggregate query of a result column over the whole source table; <see langword="null"/> when the source is unknown.</summary>
    internal Func<int, CancellationToken, Task<ServerStatistics?>>? ServerStats { get; set; }

    /// <summary>Gets the result columns that have at least one foreign key that can be followed; empty when the source is unknown.</summary>
    public IReadOnlySet<int> NavigableColumns { get; private set; } = EmptyColumns;

    /// <summary>Tells whether a cell shows the follow button: a key of its column has a value in every column and the row is not deleted. Allocation-free, called for every visible cell on every frame.</summary>
    /// <param name="row">The row index in <see cref="DisplayGrid"/>.</param>
    /// <param name="column">The result column index.</param>
    /// <returns><see langword="true"/> when at least one key can be followed from the cell.</returns>
    public bool CanFollowAt(long row, int column)
    {
        if (!_followable.TryGetValue(column, out var keys) || DisplayGrid is not { } grid
            || row < 0 || row >= grid.RowCount || EditController?.GetRowState(row) == RowState.Deleted)
            return false;
        foreach (var (_, ordinals) in keys)
        {
            if (HasValues(grid, row, ordinals))
                return true;
        }

        return false;
    }

    private static bool HasValues(IGridDataSource grid, long row, int[] ordinals)
    {
        foreach (var ordinal in ordinals)
        {
            if (grid.GetCell(row, ordinal) is null)
                return false;
        }

        return true;
    }

    /// <summary>Lists the keys a cell can follow, in schema order.</summary>
    /// <param name="row">The row index in <see cref="DisplayGrid"/>.</param>
    /// <param name="column">The result column index.</param>
    /// <returns>The keys whose columns all have a value at the row; empty when <see cref="CanFollowAt"/> is false.</returns>
    public IReadOnlyList<ForeignKeyInfo> FollowChoicesAt(long row, int column)
    {
        if (!CanFollowAt(row, column))
            return [];
        var grid = DisplayGrid!;
        return [.. _followable[column].Where(k => HasValues(grid, row, k.Ordinals)).Select(k => k.Key)];
    }

    /// <summary>Gets the tooltip of the follow button of a cell.</summary>
    /// <param name="row">The row index in <see cref="DisplayGrid"/>.</param>
    /// <param name="column">The result column index.</param>
    /// <param name="gesture">The shortcut to append in parentheses, or an empty string.</param>
    /// <returns>The text, or <see langword="null"/> when the cell cannot follow a key.</returns>
    public string? FollowTipAt(long row, int column, string gesture)
    {
        var choices = FollowChoicesAt(row, column);
        if (choices.Count == 0)
            return null;
        var text = choices.Count == 1
            ? UiText.Format("results.fk.open", choices[0].ReferencedTable, string.Join(", ", choices[0].ReferencedColumns))
            : UiText.Format("results.fk.openChoose", choices.Count);
        return gesture.Length == 0 ? text : $"{text} ({gesture})";
    }

    /// <summary>Gets the text of one item of the choice menu: identifiers only.</summary>
    /// <param name="key">The foreign key.</param>
    /// <returns>The referenced table, its columns and the local columns.</returns>
    public static string FollowChoiceText(ForeignKeyInfo key) =>
        $"{key.ReferencedTable} · {string.Join(", ", key.ReferencedColumns)} ({string.Join(", ", key.Columns)})";

    /// <summary>Gets whether the result is known to come from one table, so that its foreign keys can be read; changes after the grid is shown.</summary>
    public bool HasSource => _source is not null;

    // Result ordinal of a source column, matched on the source column name (never the header: SELECT a AS b maps nothing).
    private int OrdinalOf(string sourceColumn) =>
        _source?.Columns.FirstOrDefault(c => string.Equals(c.Definition.Name, sourceColumn, StringComparison.OrdinalIgnoreCase))?.ResultOrdinal ?? -1;

    /// <summary>Lists the foreign keys of the source table that include a result column and whose columns are all in the result.</summary>
    /// <param name="column">The result column index.</param>
    /// <returns>The keys, empty when the source table is unknown or the column is not a plain column of it.</returns>
    public IReadOnlyList<ForeignKeyInfo> ForeignKeysAt(int column)
    {
        if (_source is null)
            return [];
        return [.. _source.Table.ForeignKeys.Where(fk =>
            fk.Columns.Any(c => OrdinalOf(c) == column) && fk.Columns.All(c => OrdinalOf(c) >= 0))];
    }

    /// <summary>Lists the foreign keys of other tables (and of the source table itself) that point to the source table, when the referenced columns are all in the result.</summary>
    /// <param name="row">The row index; the list does not depend on it, a <see langword="null"/> key only disables <see cref="OpenReferencingRowsCommand"/>.</param>
    /// <returns>The referencing keys, empty when the source table is unknown.</returns>
    public IReadOnlyList<ReferencingKey> ReferencingTables(int row)
    {
        _ = row;
        if (_source is null)
            return [];
        var table = _source.Table;
        return [.. _schema.Tables
            .SelectMany(t => t.ForeignKeys.Select(fk => new ReferencingKey(t, fk)))
            .Where(r => SameTable(r.Key, table) && r.Key.ReferencedColumns.All(c => OrdinalOf(c) >= 0))];
    }

    private bool SameTable(ForeignKeyInfo fk, TableInfo table) =>
        string.Equals(fk.ReferencedTable, table.Name, StringComparison.OrdinalIgnoreCase)
        && (fk.ReferencedSchema is null
            ? _schema.FindTable(null, fk.ReferencedTable) == table
            : string.Equals(fk.ReferencedSchema, table.Schema, StringComparison.OrdinalIgnoreCase));

    /// <summary>Gets whether the key can be followed from a row: no key column is <see langword="null"/>.</summary>
    /// <param name="jump">The row and key.</param>
    /// <returns><see langword="true"/> when the request can be built.</returns>
    public bool CanFollow(KeyJump jump) => Build(jump) is not null;

    private FollowRequest? Build(KeyJump jump)
    {
        if (_source is null || DisplayGrid is not { } grid || jump.Row < 0 || jump.Row >= grid.RowCount)
            return null;
        var referencing = jump.Child is not null;
        // Values come from the result columns the key reads in the source table; the SQL filters the other table.
        var read = referencing ? jump.Key.ReferencedColumns : jump.Key.Columns;
        var filter = referencing ? jump.Key.Columns : jump.Key.ReferencedColumns;
        var target = referencing ? jump.Child : _schema.FindTable(jump.Key.ReferencedSchema, jump.Key.ReferencedTable);
        if (target is null || read.Count != filter.Count)
            return null;
        List<ParameterValue> values = [];
        List<string> predicates = [];
        // The sigil must be one the dialect's tokenizer reads as a parameter, or the text reaches the server unbound (":p1" is a syntax error on PostgreSQL, MySQL and SQL Server).
        var sigil = Dialect is DatabaseDialect.Oracle or DatabaseDialect.Informix ? ':' : '@';
        for (var i = 0; i < read.Count; i++)
        {
            var ordinal = OrdinalOf(read[i]);
            if (ordinal < 0 || grid.GetCell(jump.Row, ordinal) is not { } cell)
                return null;
            var name = $"p{i + 1}";
            // shortcut: a key the reader returned as text (PostgreSQL enums, inet, ranges: PostgresResultReader falls back to GetString) still binds as text and fails on PostgreSQL; add a cast per dialect if such keys are reported.
            values.Add(new ParameterValue(name, CellFormatter.Format(cell, grid.Columns[ordinal]), false, cell));
            predicates.Add($"{SqlQuoting.Quote(filter[i], Dialect)} = {sigil}{name}");
        }

        return new FollowRequest($"SELECT * FROM {SqlQuoting.QualifiedName(target.Schema, target.Name, Dialect)} WHERE {string.Join(" AND ", predicates)}", values);
    }

    /// <summary>Opens the row a foreign key of the row points to (a new query tab).</summary>
    /// <param name="jump">The row and the key; <see cref="KeyJump.Child"/> is <see langword="null"/>.</param>
    [RelayCommand(CanExecute = nameof(CanFollow))]
    private void OpenReferencedRow(KeyJump jump) => Raise(jump with { Child = null });

    /// <summary>Lists the rows of another table that reference the row (a new query tab).</summary>
    /// <param name="jump">The row, the referencing key and the table that holds it.</param>
    [RelayCommand(CanExecute = nameof(CanFollow))]
    private void OpenReferencingRows(KeyJump jump) => Raise(jump);

    private void Raise(KeyJump jump)
    {
        if (Build(jump) is { } request)
            FollowRequested?.Invoke(request);
    }
}
