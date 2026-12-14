using System.Text;
using Squill.Core;

namespace Squill.Sql.Refactoring;

/// <summary>One replacement of a rename.</summary>
/// <param name="Range">The identifier to replace, in the planned text.</param>
/// <param name="Replacement">The new spelling, quoted when the dialect needs it.</param>
public sealed record RenameEdit(TextRange Range, string Replacement);

/// <summary>An occurrence of the name that the planner did not dare to edit.</summary>
/// <param name="Range">The identifier, in the planned text.</param>
/// <param name="Reason">Why it was left alone: <c>unresolved</c> (no single owner found) or <c>unparsed</c> (the text does not parse and the name is not qualified).</param>
public sealed record RenameSkip(TextRange Range, string Reason);

/// <summary>The edits that rename a table or a column inside one text, and the occurrences left alone.</summary>
/// <param name="Edits">The replacements in source order, never overlapping.</param>
/// <param name="Skipped">The occurrences of the name that could not be tied to the target, in source order.</param>
public sealed record RenamePlan(IReadOnlyList<RenameEdit> Edits, IReadOnlyList<RenameSkip> Skipped)
{
    /// <summary>Applies <see cref="Edits"/> to <paramref name="text"/>.</summary>
    /// <param name="text">The text the plan was computed for.</param>
    /// <returns>The renamed text.</returns>
    public string ApplyTo(string text)
    {
        var result = new StringBuilder(text.Length);
        var from = 0;
        foreach (var edit in Edits)
        {
            result.Append(text, from, edit.Range.Start - from).Append(edit.Replacement);
            from = edit.Range.End;
        }

        return result.Append(text, from, text.Length - from).ToString();
    }
}
