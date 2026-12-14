namespace Squill.Presentation.Query;

/// <summary>A value for a named statement parameter, typed by the user or taken from a result grid cell.</summary>
/// <param name="Name">Parameter name without its sigil.</param>
/// <param name="Text">Entered or displayed text; bound only when <paramref name="Value"/> is <see langword="null"/>.</param>
/// <param name="IsNull">Whether the parameter is bound to SQL NULL, ignoring <paramref name="Text"/> and <paramref name="Value"/>.</param>
/// <param name="Value">The typed value to bind instead of <paramref name="Text"/>, set when the value comes from a grid cell (a followed foreign key); <see langword="null"/> for values typed in the parameters panel.</param>
public sealed record ParameterValue(string Name, string? Text, bool IsNull, object? Value = null)
{
    /// <summary>Gets what is handed to the provider: <see langword="null"/> for SQL NULL, else the typed value, else the text.</summary>
    internal object? Bound => IsNull ? null : Value ?? Text;
}
