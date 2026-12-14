using Squill.Presentation.Localization;

namespace Squill.Presentation.Refactoring;

/// <summary>What a line of the flattened rename preview is.</summary>
public enum RenamePreviewRowKind
{
    /// <summary>The caption of a source or text.</summary>
    Header,

    /// <summary>A DDL statement.</summary>
    Statement,

    /// <summary>The line number of an edit.</summary>
    Line,

    /// <summary>A line as it is.</summary>
    Before,

    /// <summary>A line once renamed.</summary>
    After,

    /// <summary>An occurrence left alone, with its reason.</summary>
    Skipped,
}

/// <summary>One line of the flattened rename preview.</summary>
/// <param name="Kind">What the line is, so the head can style it.</param>
/// <param name="Text">The text to show.</param>
public sealed record RenamePreviewRow(RenamePreviewRowKind Kind, string Text);

/// <summary>Turns the grouped preview into the flat list both heads draw: header, then the statements or, per edit, the line number and the before and after lines.</summary>
public static class RenamePreviewRows
{
    /// <summary>Flattens a preview.</summary>
    /// <param name="groups">The groups of <see cref="RenameRefactoringViewModel.Preview"/>.</param>
    /// <returns>The rows, in display order.</returns>
    public static IReadOnlyList<RenamePreviewRow> Flatten(IEnumerable<RenamePreviewGroup> groups)
    {
        List<RenamePreviewRow> rows = [];
        foreach (var group in groups)
        {
            rows.Add(new(RenamePreviewRowKind.Header, group.Label.Length == 0 ? group.Source : $"{group.Source}: {group.Label}"));
            rows.AddRange(group.Statements.Select(s => new RenamePreviewRow(RenamePreviewRowKind.Statement, s)));
            foreach (var edit in group.Edits)
            {
                rows.Add(new(RenamePreviewRowKind.Line, UiText.Format("rename.dialog.line", edit.Line)));
                rows.Add(new(RenamePreviewRowKind.Before, edit.Before));
                rows.Add(new(RenamePreviewRowKind.After, edit.After));
            }

            rows.AddRange(group.Skipped.Select(s => new RenamePreviewRow(RenamePreviewRowKind.Skipped, UiText.Format("rename.dialog.skipped", s.Line, s.Reason))));
        }

        return rows;
    }
}
