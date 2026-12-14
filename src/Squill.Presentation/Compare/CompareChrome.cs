using Squill.Core;
using Squill.Core.Data.Compare;
using Squill.Core.Schema.Compare;
using Squill.Presentation.Localization;

namespace Squill.Presentation.Compare;

/// <summary>Texts and brush keys of the schema and data compare views that both heads draw the same way.</summary>
public static class CompareChrome
{
    /// <summary>Gets the label of the button that runs the script.</summary>
    /// <param name="isExecuting"><see langword="true"/> while the script runs.</param>
    /// <param name="environment">The environment of the target.</param>
    /// <returns>The localized label.</returns>
    public static string ExecuteLabel(bool isExecuting, ConnectionEnvironment environment) =>
        isExecuting ? UiText.Get("compare.running")
        : environment == ConnectionEnvironment.Production ? UiText.Format("compare.executeIn", UiText.Get("status.production"))
        : UiText.Get("compare.execute");

    /// <summary>Gets the message under the schema script: an error, the result, a failure or the script notes.</summary>
    /// <param name="vm">The schema comparison.</param>
    /// <returns>The text (empty for none) and the brush key of its color.</returns>
    public static (string Text, string Brush) SchemaMessage(SchemaCompareViewModel vm)
    {
        ArgumentNullException.ThrowIfNull(vm);
        return vm.ExecuteError.Length > 0 ? (vm.ExecuteError, "SquillDangerBrush")
            : vm.ExecuteSummary.Length > 0 ? (vm.ExecuteSummary, "SquillSuccessBrush")
            : vm.FailureText.Length > 0 ? (vm.FailureText, "SquillDangerBrush")
            : (string.Join("\n", vm.ScriptNotes), "SquillWarningBrush");
    }

    /// <summary>Gets the message under the data script: an error, the result, a failure, a key problem or the truncation notice.</summary>
    /// <param name="vm">The data comparison.</param>
    /// <returns>The text (empty for none) and the brush key of its color.</returns>
    public static (string Text, string Brush) DataMessage(DataCompareViewModel vm)
    {
        ArgumentNullException.ThrowIfNull(vm);
        return vm.ExecuteError.Length > 0 ? (vm.ExecuteError, "SquillDangerBrush")
            : vm.ExecuteSummary.Length > 0 ? (vm.ExecuteSummary, "SquillSuccessBrush")
            : vm.FailureText.Length > 0 ? (vm.FailureText, "SquillDangerBrush")
            : vm.KeyProblem.Length > 0 ? (vm.KeyProblem, "SquillDangerBrush")
            : vm.Summary is { Truncated: true } ? (UiText.Format("datacompare.truncated", RowComparer.DefaultMaxDifferences), "SquillWarningBrush")
            : ("", "SquillFg2Brush");
    }

    /// <summary>Gets the text of the schema compare view while no item is selected.</summary>
    /// <param name="vm">The schema comparison.</param>
    /// <returns>The localized text.</returns>
    public static string SchemaEmptyText(SchemaCompareViewModel vm)
    {
        ArgumentNullException.ThrowIfNull(vm);
        return vm.PairMessage.Length > 0 ? vm.PairMessage : vm.State switch
        {
            CompareState.Ready when vm.TotalCount == 0 && vm.CrossRows.Count > 0 => UiText.Get("compare.pickItem"),
            CompareState.Ready when vm.TotalCount == 0 => UiText.Get("compare.noDifferences"),
            CompareState.Ready => UiText.Get("compare.pickItem"),
            _ => UiText.Get("compare.pickEndpoints"),
        };
    }

    /// <summary>Gets the text of the data compare view while no item is selected.</summary>
    /// <param name="vm">The data comparison.</param>
    /// <returns>The localized text.</returns>
    public static string DataEmptyText(DataCompareViewModel vm)
    {
        ArgumentNullException.ThrowIfNull(vm);
        return vm.State switch
        {
            CompareState.Ready when vm.Items.Count == 0 => UiText.Get("datacompare.noDifferences"),
            CompareState.Ready => UiText.Get("datacompare.pickItem"),
            _ => UiText.Get("datacompare.pickTables"),
        };
    }

    /// <summary>Gets the brush keys of a schema difference.</summary>
    /// <param name="kind">The kind of the difference.</param>
    /// <returns>The badge background and the foreground, which also colors the list glyph.</returns>
    public static (string Back, string Fore) SchemaKindBrushes(DifferenceKind kind) => kind switch
    {
        DifferenceKind.Added => ("SquillCellAddedBrush", "SquillSuccessBrush"),
        DifferenceKind.Removed => ("SquillCellDeletedBrush", "SquillDangerBrush"),
        _ => ("SquillAccentSoftBrush", "SquillAccentTextBrush"),
    };

    /// <summary>Gets the brush keys and the glyph of a row difference.</summary>
    /// <param name="kind">The kind of the difference.</param>
    /// <returns>The badge background, the foreground and the glyph.</returns>
    public static (string Back, string Fore, string Glyph) DataKindStyle(RowDifferenceKind kind) => kind switch
    {
        RowDifferenceKind.OnlyInSource => ("SquillCellAddedBrush", "SquillSuccessBrush", "+"),
        RowDifferenceKind.OnlyInTarget => ("SquillCellDeletedBrush", "SquillDangerBrush", "-"),
        _ => ("SquillAccentSoftBrush", "SquillAccentTextBrush", "~"),
    };

    /// <summary>Gets the badge text of a row difference.</summary>
    /// <param name="kind">The kind of the difference.</param>
    /// <returns>The localized text.</returns>
    public static string DataKindText(RowDifferenceKind kind) => UiText.Format(kind switch
    {
        RowDifferenceKind.OnlyInSource => "datacompare.onlySource",
        RowDifferenceKind.OnlyInTarget => "datacompare.onlyTarget",
        _ => "datacompare.changed",
    }, "").Trim();

    /// <summary>Gets the index of the selected item for a combo box that holds plain strings.</summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="items">The items in the combo box order.</param>
    /// <param name="selected">The selected item, if any.</param>
    /// <returns>The index, or -1 for none.</returns>
    public static int IndexOf<T>(IReadOnlyList<T> items, T? selected) where T : class
    {
        ArgumentNullException.ThrowIfNull(items);
        if (selected is null)
        {
            return -1;
        }

        for (var i = 0; i < items.Count; i++)
        {
            if (EqualityComparer<T>.Default.Equals(items[i], selected))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>Gets the item a combo box selection points at.</summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="items">The items in the combo box order.</param>
    /// <param name="index">The selected index, -1 for none.</param>
    /// <returns>The item, or <see langword="null"/> when the index is outside the list.</returns>
    public static T? At<T>(IReadOnlyList<T> items, int index) where T : class
    {
        ArgumentNullException.ThrowIfNull(items);
        return index >= 0 && index < items.Count ? items[index] : null;
    }
}
