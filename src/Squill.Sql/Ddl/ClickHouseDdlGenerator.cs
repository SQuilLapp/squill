using Squill.Core.Design;

namespace Squill.Sql.Ddl;

/// <summary>DDL generator for ClickHouse, which is read-only in SQuilL: every method refuses.</summary>
internal sealed class ClickHouseDdlGenerator : IDdlGenerator
{
    private const string Message = "ClickHouse connections are read-only in SQuilL.";

    /// <inheritdoc/>
    public IReadOnlyList<string> CreateTable(TableDesign table) => throw new NotSupportedException(Message);

    /// <inheritdoc/>
    public IReadOnlyList<string> DropTable(string? schema, string name) => throw new NotSupportedException(Message);

    /// <inheritdoc/>
    public IReadOnlyList<string> Alter(TableDesign original, TableDesign edited) => throw new NotSupportedException(Message);
}
