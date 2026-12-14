namespace Squill.Core.Schema.CrossEngine;

/// <summary>Identifier mapping of the SQLite to PostgreSQL pair: names are kept unchanged and SQLite tables land in one chosen schema; quoting is done when the script is written (P21-69), where <c>Squill.Sql</c> is reachable.</summary>
/// <param name="TargetSchema">The PostgreSQL schema that receives the tables; <c>public</c> by default.</param>
public sealed record CrossEngineNames(string TargetSchema = "public")
{
    /// <summary>The target schema and the unchanged name of a SQLite table.</summary>
    /// <param name="sqliteTable">Table name in SQLite.</param>
    /// <returns>The schema and table name on the PostgreSQL side.</returns>
    public (string Schema, string Name) Table(string sqliteTable) => (TargetSchema, sqliteTable);
}
