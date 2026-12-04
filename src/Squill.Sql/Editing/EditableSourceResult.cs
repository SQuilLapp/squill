using Squill.Core.Editing;

namespace Squill.Sql.Editing;

/// <summary>Verdict of <see cref="EditableSourceAnalyzer"/>: exactly one of the two values is set.</summary>
/// <param name="Target">The table the result maps to, or <see langword="null"/> when the result is read-only.</param>
/// <param name="Reason">An <see cref="EditableSourceReasons"/> code saying why the result is read-only; <see langword="null"/> when editable.</param>
/// <param name="Argument">The value the reason text needs (the key column name for <see cref="EditableSourceReasons.KeyNotSelected"/>), or <see langword="null"/>.</param>
public sealed record EditableSourceResult(EditTarget? Target, string? Reason, string? Argument);
