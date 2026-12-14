using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Squill.Presentation.Localization;
using Squill.Presentation.Query;

namespace Squill.App.WinUI.Views;

/// <summary>The Script result: one code-built row per statement (status glyph, first line, rows, time); a click selects the statement in the editor. Rows of failed statements use the error colour.</summary>
internal sealed partial class ScriptReportView : UserControl
{
    private readonly StackPanel _list = new();

    /// <summary>Creates an empty view.</summary>
    public ScriptReportView() => Content = new ScrollViewer { Content = _list };

    /// <summary>Shows a report.</summary>
    /// <param name="report">The report, or <see langword="null"/> to clear.</param>
    public void Show(ScriptReportViewModel? report)
    {
        _list.Children.Clear();
        if (report is null)
            return;
        var mono = (FontFamily)Application.Current.Resources["SquillFontMono"];
        Brush Brush(string key) => Tokens.Brush(this, key);
        if (report.GridsDropped)
            _list.Children.Add(new TextBlock { Text = UiText.Format("script.gridsDropped", ScriptReportViewModel.MaxKeptGrids), Margin = new Thickness(12, 8, 12, 4), TextWrapping = TextWrapping.Wrap, Foreground = Brush("SquillFg3Brush") });
        foreach (var row in report.Rows)
        {
            var failed = row.Status == ScriptStatementStatus.Failed;
            var dim = row.Status is ScriptStatementStatus.Skipped or ScriptStatementStatus.Cancelled;
            var ink = failed ? Brush("SquillDangerBrush") : dim ? Brush("SquillFg3Brush") : Brush("SquillFgBrush");
            var glyph = row.Status switch { ScriptStatementStatus.Ok => "✓", ScriptStatementStatus.Failed => "✕", ScriptStatementStatus.Skipped => "–", _ => "■" };
            var grid = new Grid { ColumnSpacing = 10, Padding = new Thickness(12, 4, 12, 4), Background = new SolidColorBrush(Windows.UI.Color.FromArgb(0, 0, 0, 0)) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(90) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(80) });
            grid.RowDefinitions.Add(new RowDefinition());
            grid.RowDefinitions.Add(new RowDefinition());
            Add(grid, Text(glyph, ink, mono), 0, 0);
            Add(grid, Text($"L{row.Line}", Brush("SquillFg3Brush"), mono), 1, 0);
            var statement = Text(row.Text, ink, mono);
            statement.TextTrimming = TextTrimming.CharacterEllipsis;
            Add(grid, statement, 2, 0);
            var rows = Text(row.Rows is { } n ? n.ToString("N0", System.Globalization.CultureInfo.CurrentCulture) : row.Status == ScriptStatementStatus.Skipped ? UiText.Get("script.row.skipped") : "", ink, mono);
            rows.HorizontalAlignment = HorizontalAlignment.Right;
            Add(grid, rows, 3, 0);
            var time = Text(dim ? "" : row.Duration.TotalMilliseconds.ToString("N0", System.Globalization.CultureInfo.CurrentCulture) + " ms", Brush("SquillFg2Brush"), mono);
            time.HorizontalAlignment = HorizontalAlignment.Right;
            Add(grid, time, 4, 0);
            if (row.Error.Length > 0)
            {
                var error = Text(row.Error, ink, mono);
                error.TextWrapping = TextWrapping.Wrap;
                error.IsTextSelectionEnabled = true;
                Add(grid, error, 2, 1);
                Grid.SetColumnSpan(error, 3);
            }

            var current = row;
            grid.Tapped += (_, _) => report.SelectRow(current);
            _list.Children.Add(grid);
        }
    }

    private static TextBlock Text(string text, Brush foreground, FontFamily font) => new() { Text = text, Foreground = foreground, FontFamily = font, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };

    private static void Add(Grid grid, FrameworkElement element, int column, int row)
    {
        Grid.SetColumn(element, column);
        Grid.SetRow(element, row);
        grid.Children.Add(element);
    }
}
