namespace Squill.Sql.Refactoring;

/// <summary>What a rename applies to.</summary>
public enum RenameTargetKind
{
    /// <summary>A table or a view.</summary>
    Table,

    /// <summary>A column of a table.</summary>
    Column,
}

/// <summary>The table or column to rename.</summary>
/// <param name="Kind">Whether it is a table or a column.</param>
/// <param name="Schema">The schema of the table, or <see langword="null"/> when unknown.</param>
/// <param name="Table">The table that owns a column; <see langword="null"/> for a table.</param>
/// <param name="Name">The current name of the table or column.</param>
public sealed record RenameTarget(RenameTargetKind Kind, string? Schema, string? Table, string Name)
{
    /// <summary>Creates the target of a table rename.</summary>
    /// <param name="schema">The schema, or <see langword="null"/>.</param>
    /// <param name="name">The table name.</param>
    /// <returns>The target.</returns>
    public static RenameTarget ForTable(string? schema, string name) => new(RenameTargetKind.Table, schema, null, name);

    /// <summary>Creates the target of a column rename.</summary>
    /// <param name="schema">The schema of the table, or <see langword="null"/>.</param>
    /// <param name="table">The table that owns the column.</param>
    /// <param name="name">The column name.</param>
    /// <returns>The target.</returns>
    public static RenameTarget ForColumn(string? schema, string table, string name) => new(RenameTargetKind.Column, schema, table, name);
}
