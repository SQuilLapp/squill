using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Squill.Presentation.Localization;
using Squill.Presentation.Query;

namespace Squill.App.Avalonia.Views;

/// <summary>The Script result: one code-built row per statement (status glyph, line, first line, rows, time); a click selects the statement in the editor. Rows of failed statements use the error colour.</summary>
internal sealed class ScriptReportView : UserControl
{
    private readonly StackPanel _list = new();

    /// <summary>Creates an empty view.</summary>
    public ScriptReportView() => Content = new ScrollViewer { Content = _list };

    /// <summary>Gets the statement rows currently shown.</summary>
    public IReadOnlyList<Grid> Rows => _list.Children.OfType<Grid>().ToList();

    /// <summary>Shows a report.</summary>
    /// <param name="report">The report, or <see langword="null"/> to clear.</param>
    public void Show(ScriptReportViewModel? report)
    {
        _list.Children.Clear();
        if (report is null)
            return;
        var mono = this.TryFindResource("SquillFontMono", ActualThemeVariant, out var font) && font is FontFamily family ? family : FontFamily.Default;
        IBrush? Brush(string key) => this.TryFindResource(key, ActualThemeVariant, out var value) ? value as IBrush : null;
        if (report.GridsDropped)
            _list.Children.Add(new TextBlock { Text = UiText.Format("script.gridsDropped", ScriptReportViewModel.MaxKeptGrids), Margin = new Thickness(12, 8, 12, 4), TextWrapping = TextWrapping.Wrap, Foreground = Brush("SquillFg3Brush") });
        foreach (var row in report.Rows)
        {
            var failed = row.Status == ScriptStatementStatus.Failed;
            var dim = row.Status is ScriptStatementStatus.Skipped or ScriptStatementStatus.Cancelled;
            var ink = failed ? Brush("SquillDangerBrush") : dim ? Brush("SquillFg3Brush") : Brush("SquillFgBrush");
            var glyph = row.Status switch { ScriptStatementStatus.Ok => "✓", ScriptStatementStatus.Failed => "✕", ScriptStatementStatus.Skipped => "–", _ => "■" };
            var grid = new Grid
            {
                ColumnSpacing = 10,
                Margin = new Thickness(12, 4),
                Background = Brushes.Transparent,
                ColumnDefinitions = { new ColumnDefinition(18, GridUnitType.Pixel), new ColumnDefinition(40, GridUnitType.Pixel), new ColumnDefinition(1, GridUnitType.Star), new ColumnDefinition(90, GridUnitType.Pixel), new ColumnDefinition(80, GridUnitType.Pixel) },
                RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto) },
            };
            Add(grid, Text(glyph, ink, mono), 0, 0);
            Add(grid, Text($"L{row.Line}", Brush("SquillFg3Brush"), mono), 1, 0);
            var statement = Text(row.Text, ink, mono);
            statement.TextTrimming = TextTrimming.CharacterEllipsis;
            Add(grid, statement, 2, 0);
            var rows = Text(row.Rows is { } n ? n.ToString("N0", CultureInfo.CurrentCulture) : row.Status == ScriptStatementStatus.Skipped ? UiText.Get("script.row.skipped") : "", ink, mono);
            rows.HorizontalAlignment = HorizontalAlignment.Right;
            Add(grid, rows, 3, 0);
            var time = Text(dim ? "" : row.Duration.TotalMilliseconds.ToString("N0", CultureInfo.CurrentCulture) + " ms", Brush("SquillFg2Brush"), mono);
            time.HorizontalAlignment = HorizontalAlignment.Right;
            Add(grid, time, 4, 0);
            if (row.Error.Length > 0)
            {
                var error = new SelectableTextBlock { Text = row.Error, Foreground = ink, FontFamily = mono, FontSize = 12, TextWrapping = TextWrapping.Wrap };
                Add(grid, error, 2, 1);
                Grid.SetColumnSpan(error, 3);
            }

            var current = row;
            grid.PointerPressed += (_, _) => report.SelectRow(current);
            _list.Children.Add(grid);
        }
    }

    private static TextBlock Text(string text, IBrush? foreground, FontFamily font) => new() { Text = text, Foreground = foreground, FontFamily = font, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };

    private static void Add(Grid grid, Control element, int column, int row)
    {
        Grid.SetColumn(element, column);
        Grid.SetRow(element, row);
        grid.Children.Add(element);
    }
}
