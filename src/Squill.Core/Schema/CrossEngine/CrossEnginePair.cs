namespace Squill.Core.Schema.CrossEngine;

/// <summary>The type mappers of the two engines of a cross-engine comparison.</summary>
/// <param name="Source">Mapper of the engine the data comes from.</param>
/// <param name="Target">Mapper of the engine the data goes to.</param>
public sealed record CrossEnginePair(ITypeMapper Source, ITypeMapper Target)
{
    internal static readonly CrossEnginePair SqliteToPostgres = new(new SqliteTypeMapper(), new PostgresTypeMapper());

    private static readonly CrossEnginePair MySqlToPostgres = new(new MySqlTypeMapper(), new PostgresTypeMapper());

    /// <summary>Finds the pair of two engines.</summary>
    /// <param name="source">The source engine.</param>
    /// <param name="target">The target engine.</param>
    /// <returns>The pair, or <see langword="null"/> when the combination is not supported.</returns>
    public static CrossEnginePair? For(DatabaseDialect source, DatabaseDialect target) => (source, target) switch
    {
        (DatabaseDialect.Sqlite, DatabaseDialect.PostgreSql) => SqliteToPostgres,
        (DatabaseDialect.MySql, DatabaseDialect.PostgreSql) => MySqlToPostgres,
        _ => null,
    };
}
