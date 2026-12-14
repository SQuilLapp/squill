using Squill.Core;
using Squill.Core.Editing;

namespace Squill.Sql.Editing;

/// <summary>The single table a result reads and which result columns are plain, unaliased columns of it.</summary>
/// <param name="Table">The source table.</param>
/// <param name="Columns">The result columns that map to a column of <paramref name="Table"/>; an aliased or computed column is absent.</param>
public sealed record SourceMapping(TableInfo Table, IReadOnlyList<EditColumn> Columns);
