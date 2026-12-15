using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Squill.Presentation.Assistant;
using Squill.Presentation.Compare;
using Squill.Presentation.Localization;

namespace Squill.App.WinUI.Views;

/// <summary>Shows the failed statement next to the proposed fix in two diff columns; only <c>Apply fix</c> changes the editor.</summary>
internal static class AssistantReviewDialog
{
    private const double RowHeight = 24;

    /// <summary>Shows the dialog over a window.</summary>
    /// <param name="root">The content of the window that owns the dialog.</param>
    /// <param name="vm">The assistant of the tab holding the failed statement.</param>
    /// <param name="fix">The SQL block proposed as the fix.</param>
    /// <returns><see langword="true"/> when the fix was applied.</returns>
    public static async Task<bool> ShowAsync(FrameworkElement root, AssistantViewModel vm, AssistantBlock fix)
    {
        Microsoft.UI.Xaml.Media.Brush Brush(string key) => Tokens.Brush(root, key);
        // The diff is aligned failed (source) -> fix (target): the left column reads the failed side as removed, the right one the fix as added.
        var mono = (Microsoft.UI.Xaml.Media.FontFamily)Application.Current.Resources["SquillFontMono"];
        var fg = Brush("SquillFgBrush");
        var grid = new Grid { ColumnSpacing = 8, RowSpacing = 4, Width = 680 };
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        foreach (var (key, column) in new[] { ("assistant.review.failed", 0), ("assistant.proposedFix", 1) })
        {
            var header = new TextBlock { Text = UiText.Get(key), FontSize = 12, Foreground = Brush("SquillFg2Brush") };
            Grid.SetColumn(header, column);
            grid.Children.Add(header);
        }

        // Plain text rows in one scroll viewer: both sides scroll together and no canvas is needed inside the popup.
        var rows = new Grid { ColumnSpacing = 8 };
        rows.ColumnDefinitions.Add(new ColumnDefinition());
        rows.ColumnDefinitions.Add(new ColumnDefinition());
        for (var i = 0; i < vm.Diff.Count; i++)
        {
            rows.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            AddCell(rows, i, 0, CompareFormat.Row(vm.Diff[i], sourceSide: true), removed: true);
            AddCell(rows, i, 1, CompareFormat.Row(vm.Diff[i], sourceSide: false), removed: false);
        }

        void AddCell(Grid target, int row, int column, (int? Number, string? Text, DdlRowKind Kind) cell, bool removed)
        {
            var changed = cell.Kind is DdlRowKind.Added or DdlRowKind.Removed;
            var text = new TextBlock { Text = cell.Text ?? "", FontFamily = mono, FontSize = 13, Margin = new Thickness(6, 2, 6, 2), Foreground = fg, TextWrapping = TextWrapping.NoWrap };
            var cellBox = new Border { Child = text, MinHeight = 24, Background = changed ? Brush(removed ? "SquillCellDeletedBrush" : "SquillCellAddedBrush") : null };
            Grid.SetRow(cellBox, row);
            Grid.SetColumn(cellBox, column);
            target.Children.Add(cellBox);
        }

        var scroll = new ScrollViewer { MaxHeight = 12 * RowHeight, Content = rows, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto };
        Grid.SetRow(scroll, 1);
        Grid.SetColumnSpan(scroll, 2);
        grid.Children.Add(scroll);

        var dialog = new ContentDialog
        {
            XamlRoot = root.XamlRoot,
            RequestedTheme = root.ActualTheme,
            Title = UiText.Get("assistant.review.title"),
            Content = grid,
            PrimaryButtonText = UiText.Get("assistant.apply"),
            PrimaryButtonStyle = (Style)Application.Current.Resources["PrimaryButtonStyle"],
            CloseButtonText = UiText.Get("dialog.cancel"),
            DefaultButton = ContentDialogButton.Close,
            Background = Brush("SquillBgRaisedBrush"),
        };
        dialog.Resources["ContentDialogMaxWidth"] = 760.0;
        dialog.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Windows.System.VirtualKey.Enter)
            {
                e.Handled = true;
                dialog.Hide();
            }
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
            return false;
        return vm.Apply(fix);
    }
}
