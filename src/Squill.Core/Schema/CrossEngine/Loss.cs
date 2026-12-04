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
        _ => CoreMessageCodes.CrossEngineLossNoEquivalent,
    };
}
