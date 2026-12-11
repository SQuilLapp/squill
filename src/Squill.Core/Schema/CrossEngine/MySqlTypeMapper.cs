namespace Squill.Core.Schema.CrossEngine;

/// <summary>Type mapper of MySQL and MariaDB, reading the <c>COLUMN_TYPE</c> text the schema reader reports.</summary>
public sealed class MySqlTypeMapper : ITypeMapper
{
    /// <inheritdoc />
    public DatabaseDialect Dialect => DatabaseDialect.MySql;

    /// <inheritdoc />
    public (NeutralType Type, Loss? Loss) ToNeutral(string typeText, bool isSinglePrimaryKey = false)
    {
        var (parsed, first, second) = TypeText.Parse(typeText);
        // zerofill is deprecated in MySQL 8: ignored.
        var name = parsed.Replace(" zerofill", "", StringComparison.Ordinal);
        var unsigned = name.EndsWith(" unsigned", StringComparison.Ordinal);
        if (unsigned) name = name[..^" unsigned".Length];
        var widened = unsigned ? new Loss(LossKind.UnsignedWidened, typeText) : null;

        return name switch
        {
            "tinyint" when first == 1 && !unsigned => (new NeutralType(NeutralFamily.Boolean), null),
            "tinyint" => (Whole(16), null),
            "smallint" => (Whole(unsigned ? 32 : 16), null),
            "mediumint" => (Whole(32), null),
            "int" or "integer" => (Whole(unsigned ? 64 : 32), null),
            "bigint" => unsigned ? (new NeutralType(NeutralFamily.DecimalNumber, Precision: 20, Scale: 0), widened) : (Whole(64), null),
            "year" => (Whole(16), null),
            "bit" => first is null or 1 ? (new NeutralType(NeutralFamily.Boolean), null) : (new NeutralType(NeutralFamily.Binary), null),
            "decimal" or "numeric" or "dec" or "fixed" => (new NeutralType(NeutralFamily.DecimalNumber, Precision: first ?? 10, Scale: second ?? 0), widened),
            "float" => (new NeutralType(NeutralFamily.FloatingPoint, Precision: 24), widened),
            "double" or "real" or "double precision" => (new NeutralType(NeutralFamily.FloatingPoint, Precision: 53), widened),
            "char" => (new NeutralType(NeutralFamily.Text, Length: first ?? 1), null),
            "varchar" => (new NeutralType(NeutralFamily.Text, Length: first), first is null ? new Loss(LossKind.LengthUnknown, typeText) : null),
            "tinytext" or "text" or "mediumtext" or "longtext" => (new NeutralType(NeutralFamily.Text), null),
            "enum" or "set" => (new NeutralType(NeutralFamily.Text), new Loss(LossKind.EnumAsText, typeText)),
            "binary" or "varbinary" or "tinyblob" or "blob" or "mediumblob" or "longblob" => (new NeutralType(NeutralFamily.Binary), null),
            "date" => (new NeutralType(NeutralFamily.Date), null),
            "time" => (new NeutralType(NeutralFamily.Time), new Loss(LossKind.TimeRange, typeText)),
            "datetime" or "timestamp" => (new NeutralType(NeutralFamily.DateTime), null),
            "json" => (new NeutralType(NeutralFamily.Json), null),
            _ => (new NeutralType(NeutralFamily.Unknown), new Loss(LossKind.NoEquivalent, typeText ?? "")),
        };

        static NeutralType Whole(int bits) => new(NeutralFamily.WholeNumber, Precision: bits);
    }

    /// <inheritdoc />
    public (string TypeText, Loss? Loss) FromNeutral(NeutralType type) => type.Family switch
    {
        NeutralFamily.WholeNumber => (type.Precision switch { <= 16 => "smallint", <= 32 => "int", _ => "bigint" }, null),
        NeutralFamily.DecimalNumber => type.Precision is { } p
            ? ($"decimal({p},{type.Scale ?? 0})", null)
            : ("decimal", new Loss(LossKind.PrecisionUnknown, "decimal")),
        NeutralFamily.FloatingPoint => (type.Precision is <= 24 ? "float" : "double", null),
        NeutralFamily.Text => (type.Length is { } n ? $"varchar({n})" : "text", null),
        NeutralFamily.Binary => ("longblob", null),
        NeutralFamily.Boolean => ("tinyint(1)", null),
        NeutralFamily.Date => ("date", null),
        NeutralFamily.Time => ("time", null),
        NeutralFamily.DateTime => ("datetime", null),
        NeutralFamily.DateTimeOffset => ("datetime", new Loss(LossKind.NoEquivalent, "datetime with offset")),
        NeutralFamily.Json => ("json", null),
        NeutralFamily.Uuid => ("char(36)", new Loss(LossKind.NoEquivalent, "uuid")),
        _ => ("text", new Loss(LossKind.NoEquivalent, type.Family.ToString())),
    };
}
