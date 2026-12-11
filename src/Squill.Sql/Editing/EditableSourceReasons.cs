namespace Squill.Sql.Editing;

/// <summary>Stable codes of the reasons <see cref="EditableSourceAnalyzer"/> gives for a read-only result; the UI maps each to the text <c>query.readOnly.{code}</c>.</summary>
public static class EditableSourceReasons
{
    /// <summary>The text is not exactly one valid statement.</summary>
    public const string NotSingleStatement = "notSingleStatement";

    /// <summary>The statement is not a plain SELECT.</summary>
    public const string NotPlainSelect = "notPlainSelect";

    /// <summary>The query is aggregated or uses WITH or DISTINCT.</summary>
    public const string Aggregated = "aggregated";

    /// <summary>The query does not read from a single table reference.</summary>
    public const string NotSingleTable = "notSingleTable";

    /// <summary>The source is unknown or is not a table.</summary>
    public const string NotTable = "notTable";

    /// <summary>The table has no primary key.</summary>
    public const string NoPrimaryKey = "noPrimaryKey";

    /// <summary>Two result columns have the same name.</summary>
    public const string DuplicateColumns = "duplicateColumns";

    /// <summary>A primary key column is not selected; the argument is its name.</summary>
    public const string KeyNotSelected = "keyNotSelected";

    /// <summary>The engine is read-only in SQuilL (ClickHouse).</summary>
    public const string EngineReadOnly = "engineReadOnly";

    /// <summary>Every code.</summary>
    public static IReadOnlyList<string> All { get; } =
        [NotSingleStatement, NotPlainSelect, Aggregated, NotSingleTable, NotTable, NoPrimaryKey, DuplicateColumns, KeyNotSelected, EngineReadOnly];
}
