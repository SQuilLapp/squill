using CommunityToolkit.Mvvm.Input;
using Squill.Core;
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

    /// <summary>Raised by <see cref="OpenReferencedRowCommand"/> and <see cref="OpenReferencingRowsCommand"/>; the workspace opens a query tab and runs the request.</summary>
    public event Action<FollowRequest>? FollowRequested;

    internal void SetSource(SourceMapping? source, SchemaSnapshot schema)
    {
        _source = source;
        _schema = schema;
        OnPropertyChanged(nameof(HasSource));
    }

    /// <summary>Gets or sets the aggregate query of a result column over the whole source table; <see langword="null"/> when the source is unknown.</summary>
    internal Func<int, CancellationToken, Task<ServerStatistics?>>? ServerStats { get; set; }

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
            values.Add(new ParameterValue(name, CellFormatter.Format(cell, grid.Columns[ordinal]), false));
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
