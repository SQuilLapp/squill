namespace Squill.Core.Schema.CrossEngine;

/// <summary>Type mapper of PostgreSQL, built on the types of the data type catalogue and their usual aliases.</summary>
public sealed class PostgresTypeMapper : ITypeMapper
{
    /// <inheritdoc />
    public DatabaseDialect Dialect => DatabaseDialect.PostgreSql;

    /// <inheritdoc />
    public (NeutralType Type, Loss? Loss) ToNeutral(string typeText, bool isSinglePrimaryKey = false)
    {
        var (name, first, second) = TypeText.Parse(typeText);
        return name switch
        {
            "smallint" or "int2" => (Whole(16, false), null),
            "integer" or "int" or "int4" => (Whole(32, false), null),
            "bigint" or "int8" => (Whole(64, false), null),
            "smallserial" or "serial2" => (Whole(16, true), null),
            "serial" or "serial4" => (Whole(32, true), null),
            "bigserial" or "serial8" => (Whole(64, true), null),
            "numeric" or "decimal" => (new NeutralType(NeutralFamily.DecimalNumber, Precision: first, Scale: first is null ? null : second ?? 0),
                first is null ? new Loss(LossKind.PrecisionUnknown, typeText) : null),
            "real" or "float4" => (new NeutralType(NeutralFamily.FloatingPoint, Precision: 24), null),
            "double precision" or "float8" => (new NeutralType(NeutralFamily.FloatingPoint, Precision: 53), null),
            "text" => (new NeutralType(NeutralFamily.Text), null),
            "varchar" or "character varying" => (new NeutralType(NeutralFamily.Text, Length: first), null),
            "char" or "character" or "bpchar" => (new NeutralType(NeutralFamily.Text, Length: first ?? 1), null),
            "boolean" or "bool" => (new NeutralType(NeutralFamily.Boolean), null),
            "date" => (new NeutralType(NeutralFamily.Date), null),
            "time" or "time without time zone" => (new NeutralType(NeutralFamily.Time), null),
            "timestamp" or "timestamp without time zone" => (new NeutralType(NeutralFamily.DateTime), null),
            "timestamptz" or "timestamp with time zone" => (new NeutralType(NeutralFamily.DateTimeOffset), null),
            "uuid" => (new NeutralType(NeutralFamily.Uuid), null),
            "json" or "jsonb" => (new NeutralType(NeutralFamily.Json), null),
            "bytea" => (new NeutralType(NeutralFamily.Binary), null),
            _ => (new NeutralType(NeutralFamily.Unknown), new Loss(LossKind.NoEquivalent, typeText ?? "")),
        };

        static NeutralType Whole(int bits, bool auto) => new(NeutralFamily.WholeNumber, Precision: bits, IsAutoIncrement: auto);
    }

    /// <inheritdoc />
    public (string TypeText, Loss? Loss) FromNeutral(NeutralType type) => type.Family switch
    {
        NeutralFamily.WholeNumber => (type.Precision switch { <= 16 => "smallint", <= 32 => "integer", _ => "bigint" }, null),
        NeutralFamily.DecimalNumber => type.Precision is { } p
            ? ($"numeric({p},{type.Scale ?? 0})", null)
            : ("numeric", new Loss(LossKind.PrecisionUnknown, "numeric")),
        NeutralFamily.FloatingPoint => (type.Precision is <= 24 ? "real" : "double precision", null),
        NeutralFamily.Text => (type.Length is { } n ? $"varchar({n})" : "text", null),
        NeutralFamily.Binary => ("bytea", null),
        NeutralFamily.Boolean => ("boolean", null),
        NeutralFamily.Date => ("date", null),
        NeutralFamily.Time => ("time", null),
        NeutralFamily.DateTime => ("timestamp", null),
        NeutralFamily.DateTimeOffset => ("timestamptz", null),
        NeutralFamily.Json => ("jsonb", null),
        NeutralFamily.Uuid => ("uuid", null),
        _ => ("text", new Loss(LossKind.NoEquivalent, type.Family.ToString())),
    };
}
