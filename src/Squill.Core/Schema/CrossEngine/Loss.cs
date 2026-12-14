namespace Squill.Core.Schema.CrossEngine;

/// <summary>Why a type mapping is not exact.</summary>
public enum LossKind
{
    /// <summary>A character type without a length.</summary>
    LengthUnknown,

    /// <summary>A decimal without precision and scale.</summary>
    PrecisionUnknown,

    /// <summary>The neutral type was guessed from the type text (SQLite affinity rules).</summary>
    AffinityGuess,

    /// <summary>The target engine has no equivalent type.</summary>
    NoEquivalent,

    /// <summary>An unsigned number is widened or loses its sign constraint in the target.</summary>
    UnsignedWidened,

    /// <summary>An enumeration or set becomes plain text; the allowed values are not carried.</summary>
    EnumAsText,

    /// <summary>A time column may hold values (up to 838 hours) that the target time type rejects.</summary>
    TimeRange,
}

/// <summary>A warning attached to a type mapping that is not exact; the user must accept it in the mapping review.</summary>
/// <param name="Kind">What is approximate.</param>
/// <param name="TypeText">The type text the mapping started from.</param>
public sealed record Loss(LossKind Kind, string TypeText)
{
    /// <summary>The message code (<c>crossengine.loss.*</c>) the UI translates; its single argument is <see cref="TypeText"/>.</summary>
    public string Code => Kind switch
    {
        LossKind.LengthUnknown => CoreMessageCodes.CrossEngineLossLengthUnknown,
        LossKind.PrecisionUnknown => CoreMessageCodes.CrossEngineLossPrecisionUnknown,
        LossKind.AffinityGuess => CoreMessageCodes.CrossEngineLossAffinityGuess,
        LossKind.UnsignedWidened => CoreMessageCodes.CrossEngineLossUnsignedWidened,
        LossKind.EnumAsText => CoreMessageCodes.CrossEngineLossEnumAsText,
        LossKind.TimeRange => CoreMessageCodes.CrossEngineLossTimeRange,
        _ => CoreMessageCodes.CrossEngineLossNoEquivalent,
    };
}
