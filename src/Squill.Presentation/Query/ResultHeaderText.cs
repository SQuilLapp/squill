using Squill.Presentation.Localization;

namespace Squill.Presentation.Query;

/// <summary>Texts of the result header shared by both heads.</summary>
public static class ResultHeaderText
{
    /// <summary>Formats the pending-changes text.</summary>
    /// <param name="count">The number of pending changes.</param>
    /// <returns>The "no pending changes" text for zero, else the plural count text.</returns>
    public static string Pending(int count) =>
        count <= 0 ? UiText.Get("results.pendingNone") : UiText.FormatPlural("results.pendingChanges", count);

    /// <summary>Formats the primary-key text.</summary>
    /// <param name="keyColumns">The key column names.</param>
    /// <returns>The text with the columns joined by a comma.</returns>
    public static string PrimaryKey(IReadOnlyList<string> keyColumns) =>
        UiText.Format("results.header.primaryKey", string.Join(", ", keyColumns));

    /// <summary>Appends a keyboard gesture to a label, as in a tooltip.</summary>
    /// <param name="label">The label.</param>
    /// <param name="gesture">The gesture text, possibly empty.</param>
    /// <returns>The label alone when there is no gesture, else <c>label (gesture)</c>.</returns>
    public static string WithShortcut(string label, string gesture) =>
        gesture.Length == 0 ? label : $"{label} ({gesture})";
}
