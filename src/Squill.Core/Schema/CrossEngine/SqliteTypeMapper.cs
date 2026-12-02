namespace Squill.Core.Schema.CrossEngine;

/// <summary>Type mapper of SQLite: declared names are honoured when known, anything else follows the affinity rules.</summary>
public sealed class SqliteTypeMapper : ITypeMapper
{
    /// <inheritdoc />
    public DatabaseDialect Dialect => DatabaseDialect.Sqlite;

    /// <inheritdoc />
    public (NeutralType Type, Loss? Loss) ToNeutral(string typeText, bool isSinglePrimaryKey = false)
    {
        var (name, first, second) = TypeText.Parse(typeText);
        var whole = new NeutralType(NeutralFamily.WholeNumber, Precision: 64); // SQLite integers are always 64 bits

        if (isSinglePrimaryKey && name == "integer")
            return (whole with { IsAutoIncrement = true }, null);

        switch (name)
        {
            case "int" or "integer" or "bigint" or "int8" or "int2" or "smallint" or "tinyint" or "mediumint" or "unsigned big int":
                return (whole, null);
            case "varchar" or "nvarchar" or "char" or "nchar" or "character" or "varying character" or "native character":
                return (new NeutralType(NeutralFamily.Text, Length: first), first is null ? new Loss(LossKind.LengthUnknown, typeText) : null);
            case "text" or "clob":
                return (new NeutralType(NeutralFamily.Text), null);
            case "boolean" or "bool":
                return (new NeutralType(NeutralFamily.Boolean), null);
            case "datetime" or "timestamp":
                return (new NeutralType(NeutralFamily.DateTime), null);
            case "date":
                return (new NeutralType(NeutralFamily.Date), null);
            case "time":
                return (new NeutralType(NeutralFamily.Time), null);
            case "json" or "jsonb":
                return (new NeutralType(NeutralFamily.Json), null);
            case "uuid" or "guid":
                return (new NeutralType(NeutralFamily.Uuid), null);
            case "blob":
                return (new NeutralType(NeutralFamily.Binary), null);
            case "real" or "double" or "double precision" or "float":
                return (new NeutralType(NeutralFamily.FloatingPoint, Precision: 53), null);
            case "decimal" or "numeric":
                return (new NeutralType(NeutralFamily.DecimalNumber, Precision: first, Scale: first is null ? null : second ?? 0),
                    first is null ? new Loss(LossKind.PrecisionUnknown, typeText) : null);
        }

        // Anything else: the affinity rules of the SQLite documentation, in their order; nothing matches -> text.
        var guess = new Loss(LossKind.AffinityGuess, typeText ?? "");
        if (name.Contains("int", StringComparison.Ordinal))
            return (whole, guess);
        if (name.Contains("char", StringComparison.Ordinal) || name.Contains("clob", StringComparison.Ordinal) || name.Contains("text", StringComparison.Ordinal))
            return (new NeutralType(NeutralFamily.Text), guess);
        if (name.Contains("blob", StringComparison.Ordinal))
            return (new NeutralType(NeutralFamily.Binary), guess);
        if (name.Contains("real", StringComparison.Ordinal) || name.Contains("floa", StringComparison.Ordinal) || name.Contains("doub", StringComparison.Ordinal))
            return (new NeutralType(NeutralFamily.FloatingPoint, Precision: 53), guess);
        return (new NeutralType(NeutralFamily.Text), guess);
    }

    /// <inheritdoc />
    public (string TypeText, Loss? Loss) FromNeutral(NeutralType type) => type.Family switch
    {
        NeutralFamily.WholeNumber => ("INTEGER", null),
        NeutralFamily.DecimalNumber => (type.Precision is { } p ? $"NUMERIC({p},{type.Scale ?? 0})" : "NUMERIC", null),
        NeutralFamily.FloatingPoint => ("REAL", null),
        NeutralFamily.Text => (type.Length is { } n ? $"VARCHAR({n})" : "TEXT", null),
        NeutralFamily.Binary => ("BLOB", null),
        NeutralFamily.Boolean => ("BOOLEAN", null),
        NeutralFamily.Date => ("DATE", null),
        NeutralFamily.Time => ("TIME", null),
        NeutralFamily.DateTime or NeutralFamily.DateTimeOffset => ("DATETIME", null),
        NeutralFamily.Json => ("JSON", null),
        NeutralFamily.Uuid => ("UUID", null),
        _ => ("TEXT", new Loss(LossKind.NoEquivalent, type.Family.ToString())),
    };
}
