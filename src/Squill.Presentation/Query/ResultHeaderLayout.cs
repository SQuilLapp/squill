namespace Squill.Presentation.Query;

/// <summary>How far the result header has collapsed; each level keeps every step of the levels before it.</summary>
public enum ResultHeaderLevel
{
    /// <summary>Everything is shown with its text.</summary>
    Full = 0,

    /// <summary>The pending-changes text and the primary-key text are hidden.</summary>
    NoSecondaryText = 1,

    /// <summary>Search and Export are icon-only.</summary>
    CompactViewTools = 2,

    /// <summary>Add row, Delete and Revert are icon-only.</summary>
    CompactEditButtons = 3,

    /// <summary>The Grid | Chart control shows icons only.</summary>
    CompactViewToggle = 4,

    /// <summary>Export moves into the view row menu, Delete and Revert into the edit row menu; the rows clip rather than wrap.</summary>
    Overflow = 5,
}

/// <summary>Head-measured desired widths of the groups of the edit row, each including its own inner spacing.</summary>
/// <param name="Status">The Editable status badge.</param>
/// <param name="KeyText">The primary-key text.</param>
/// <param name="Separator">The separator before the buttons.</param>
/// <param name="ButtonsFull">Add row, Delete and Revert with their labels.</param>
/// <param name="ButtonsCompact">The same three buttons icon-only.</param>
/// <param name="AddCompact">The icon-only Add row button alone.</param>
/// <param name="Pending">The pending-changes text.</param>
public sealed record EditRowWidths(
    double Status,
    double KeyText,
    double Separator,
    double ButtonsFull,
    double ButtonsCompact,
    double AddCompact,
    double Pending);

/// <summary>Head-measured desired widths of the groups of the result header, each including its own inner spacing.</summary>
/// <param name="Chip">The selected result chip only (the other chips scroll).</param>
/// <param name="ToggleFull">The Grid | Chart control with labels.</param>
/// <param name="ToggleCompact">The Grid | Chart control icon-only.</param>
/// <param name="SearchFull">The search box with its label.</param>
/// <param name="SearchCompact">The icon-only search button.</param>
/// <param name="ExportFull">The Export button with its label.</param>
/// <param name="ExportCompact">The icon-only Export button.</param>
/// <param name="More">The "..." button.</param>
/// <param name="Edit">The edit row groups, or <see langword="null"/> when that row is hidden or read-only (it then never forces a level).</param>
public sealed record ResultHeaderWidths(
    double Chip,
    double ToggleFull,
    double ToggleCompact,
    double SearchFull,
    double SearchCompact,
    double ExportFull,
    double ExportCompact,
    double More,
    EditRowWidths? Edit);

/// <summary>The pure rule that picks the result header collapse level from measured widths.</summary>
public static class ResultHeaderLayout
{
    /// <summary>The padding on each side of a header row.</summary>
    public const double HorizontalPadding = 16;

    /// <summary>The vertical padding of a header row.</summary>
    public const double VerticalPadding = 10;

    /// <summary>The spacing between two adjacent groups.</summary>
    public const double ItemSpacing = 12;

    /// <summary>Gets the width the view row needs at a level.</summary>
    /// <param name="widths">The measured widths.</param>
    /// <param name="level">The collapse level.</param>
    /// <returns>Padding on both sides, the visible groups and one spacing between adjacent groups (the flexible space counts as one more).</returns>
    public static double ViewRowWidth(ResultHeaderWidths widths, ResultHeaderLevel level) => Row(
        [
            widths.Chip,
            level >= ResultHeaderLevel.CompactViewToggle ? widths.ToggleCompact : widths.ToggleFull,
            level >= ResultHeaderLevel.CompactViewTools ? widths.SearchCompact : widths.SearchFull,
            level >= ResultHeaderLevel.Overflow ? widths.More : level >= ResultHeaderLevel.CompactViewTools ? widths.ExportCompact : widths.ExportFull,
        ]);

    /// <summary>Gets the width the edit row needs at a level.</summary>
    /// <param name="widths">The measured widths.</param>
    /// <param name="level">The collapse level.</param>
    /// <param name="more">The width of the "..." button (<see cref="ResultHeaderWidths.More"/>), used at <see cref="ResultHeaderLevel.Overflow"/>.</param>
    /// <returns>Padding on both sides, the visible groups and one spacing between adjacent groups (the flexible space counts as one more).</returns>
    public static double EditRowWidth(EditRowWidths widths, ResultHeaderLevel level, double more)
    {
        var secondary = level < ResultHeaderLevel.NoSecondaryText;
        var buttons = level >= ResultHeaderLevel.Overflow
            ? widths.AddCompact + ItemSpacing + more
            : level >= ResultHeaderLevel.CompactEditButtons ? widths.ButtonsCompact : widths.ButtonsFull;
        List<double> groups = [widths.Status];
        if (secondary)
            groups.Add(widths.KeyText);
        groups.Add(widths.Separator);
        groups.Add(buttons);
        if (secondary)
            groups.Add(widths.Pending);
        return Row(groups);
    }

    /// <summary>Picks the first level at which both rows fit.</summary>
    /// <param name="available">The width available to a row; zero, negative or NaN means not laid out yet.</param>
    /// <param name="widths">The measured widths.</param>
    /// <returns>The first level from <see cref="ResultHeaderLevel.Full"/> to <see cref="ResultHeaderLevel.CompactViewToggle"/> that fits, else <see cref="ResultHeaderLevel.Overflow"/>.</returns>
    public static ResultHeaderLevel Choose(double available, ResultHeaderWidths widths)
    {
        if (double.IsNaN(available) || available <= 0)
            return ResultHeaderLevel.Full;
        for (var level = ResultHeaderLevel.Full; level < ResultHeaderLevel.Overflow; level++)
        {
            if (ViewRowWidth(widths, level) <= available && (widths.Edit is null || EditRowWidth(widths.Edit, level, widths.More) <= available))
                return level;
        }

        return ResultHeaderLevel.Overflow;
    }

    private static double Row(List<double> groups) =>
        2 * HorizontalPadding + groups.Sum() + groups.Count * ItemSpacing;
}
