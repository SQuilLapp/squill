namespace Squill.Core.Schema.CrossEngine;

/// <summary>The engine-independent kind of a column type.</summary>
public enum NeutralFamily
{
    /// <summary>Integer of a given bit width (<see cref="NeutralType.Precision"/>).</summary>
    WholeNumber,

    /// <summary>Exact decimal with precision and scale.</summary>
    DecimalNumber,

    /// <summary>Approximate binary floating point; <see cref="NeutralType.Precision"/> is the mantissa bits (24 or 53).</summary>
    FloatingPoint,

    /// <summary>Character data, optionally with a maximum length.</summary>
    Text,

    /// <summary>Raw bytes.</summary>
    Binary,

    /// <summary>True or false.</summary>
    Boolean,

    /// <summary>A date without time.</summary>
    Date,

    /// <summary>A time of day.</summary>
    Time,

    /// <summary>A date and time without offset.</summary>
    DateTime,

    /// <summary>A date and time with an offset or time zone.</summary>
    DateTimeOffset,

    /// <summary>A JSON document.</summary>
    Json,

    /// <summary>A UUID.</summary>
    Uuid,

    /// <summary>A type with no neutral counterpart.</summary>
    Unknown,
}

/// <summary>A column type independent of any engine.</summary>
/// <param name="Family">The kind of type.</param>
/// <param name="Length">Maximum length of a <see cref="NeutralFamily.Text"/> column, or <see langword="null"/> when unbounded or unknown.</param>
/// <param name="Precision">Bit width of a whole number, digits of a decimal, mantissa bits of a floating point; <see langword="null"/> when unknown.</param>
/// <param name="Scale">Digits after the decimal point of a decimal.</param>
/// <param name="IsAutoIncrement">Whether the engine generates the value.</param>
public sealed record NeutralType(NeutralFamily Family, int? Length = null, int? Precision = null, int? Scale = null, bool IsAutoIncrement = false);
