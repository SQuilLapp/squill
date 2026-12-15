using Avalonia;
using Avalonia.Controls;
using Squill.App.Avalonia.Controls;
using Squill.Presentation.Assistant;
using Squill.Presentation.Compare;
using Squill.Presentation.Localization;

namespace Squill.App.Avalonia.Views;

/// <summary>Shows the failed statement next to the proposed fix in two linked diff panes; only <c>Apply fix</c> changes the editor.</summary>
internal sealed class AssistantReviewWindow : AssistantDialogWindow
{
    private readonly AssistantViewModel _vm;
    private readonly AssistantBlock _fix;

    /// <summary>Creates the dialog.</summary>
    /// <param name="vm">The assistant of the tab holding the failed statement.</param>
    /// <param name="fix">The SQL block proposed as the fix.</param>
    public AssistantReviewWindow(AssistantViewModel vm, AssistantBlock fix)
        : base(UiText.Get("assistant.review.title"), 820, 520, UiText.Get("assistant.apply"))
    {
        _vm = vm;
        _fix = fix;
        var diff = Reversed(vm.Diff);
        // The failed side is the "target" of the reversed diff: it reads as removed (red -), the fix as added (green +).
        var failedPane = new DdlPane(sourceSide: false) { Name = "FailedPane", Lines = diff };
        var fixedPane = new DdlPane(sourceSide: true) { Name = "FixPane", Lines = diff };
        failedPane.Scrolled += (_, _) => fixedPane.Follow(failedPane.Offset);
        fixedPane.Scrolled += (_, _) => failedPane.Follow(fixedPane.Offset);
        var headers = new Grid { ColumnSpacing = 8, Margin = new Thickness(0, 0, 0, 4), ColumnDefinitions = { new ColumnDefinition(), new ColumnDefinition() } };
        foreach (var (key, column) in new[] { ("assistant.review.failed", 0), ("assistant.proposedFix", 1) })
        {
            var header = new TextBlock { Text = UiText.Get(key), FontSize = 12, Foreground = Brush("SquillFg2Brush") };
            Grid.SetColumn(header, column);
            headers.Children.Add(header);
        }

        AddDocked(headers, Dock.Top);
        Grid.SetColumn(fixedPane, 1);
        Body.Children.Add(new Grid { ColumnSpacing = 8, ColumnDefinitions = { new ColumnDefinition(), new ColumnDefinition() }, Children = { failedPane, fixedPane } });
    }

    /// <summary>Swaps the sides of a failed-to-fix diff, so the failed statement is the target (red, removed) and the fix the source (green, added).</summary>
    /// <param name="diff">The rows aligned failed (source) to fix (target).</param>
    /// <returns>The same rows with source and target exchanged.</returns>
    public static IReadOnlyList<AlignedLine> Reversed(IReadOnlyList<AlignedLine> diff) =>
        [.. diff.Select(l => new AlignedLine(l.TargetNumber, l.TargetText, l.SourceNumber, l.SourceText, l.Mark switch { LineMark.SourceOnly => LineMark.TargetOnly, LineMark.TargetOnly => LineMark.SourceOnly, var m => m }))];

    /// <inheritdoc />
    protected override void OnAccepted() => _vm.Apply(_fix);

    /// <summary>Shows the dialog over a window.</summary>
    /// <param name="owner">The window that owns the dialog.</param>
    /// <param name="vm">The assistant of the tab holding the failed statement.</param>
    /// <param name="fix">The SQL block proposed as the fix.</param>
    /// <returns><see langword="true"/> when the fix was applied.</returns>
    public static Task<bool> ShowAsync(Window owner, AssistantViewModel vm, AssistantBlock fix) => new AssistantReviewWindow(vm, fix).RunAsync(owner);
}
