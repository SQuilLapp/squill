namespace Squill.Core.Schema.CrossEngine;

/// <summary>Converts the column types of one engine to and from <see cref="NeutralType"/>; never throws on unknown type text.</summary>
public interface ITypeMapper
{
    /// <summary>The engine this mapper reads and writes.</summary>
    DatabaseDialect Dialect { get; }

    /// <summary>Maps a declared type to the neutral model.</summary>
    /// <param name="typeText">The type as the engine reports it.</param>
    /// <param name="isSinglePrimaryKey">Whether the column is the whole primary key (SQLite <c>INTEGER PRIMARY KEY</c> is a 64-bit identity).</param>
    /// <returns>The neutral type and the loss, if the mapping is not exact.</returns>
    (NeutralType Type, Loss? Loss) ToNeutral(string typeText, bool isSinglePrimaryKey = false);

    /// <summary>Maps a neutral type to a declared type of this engine.</summary>
    /// <param name="type">The neutral type.</param>
    /// <returns>The type text (without identity or other column options) and the loss, if the mapping is not exact.</returns>
    (string TypeText, Loss? Loss) FromNeutral(NeutralType type);
}
