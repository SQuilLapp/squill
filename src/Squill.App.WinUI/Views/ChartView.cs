using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Squill.App.WinUI.Controls;
using Squill.Presentation;
using Squill.Presentation.Localization;
using Squill.Presentation.Results.Charts;

namespace Squill.App.WinUI.Views;

/// <summary>A <see cref="ChartViewModel"/> as an options strip (kind, X, Y check list, aggregation, exports) beside a <see cref="ChartCanvas"/>.</summary>
public sealed partial class ChartView : UserControl
{
    private static readonly ChartKind[] Kinds = [ChartKind.Bar, ChartKind.Line, ChartKind.Area, ChartKind.Scatter, ChartKind.Pie];
    private static readonly string[] KindTexts = [UiText.Get("chart.kind.Bar"), UiText.Get("chart.kind.Line"), UiText.Get("chart.kind.Area"), UiText.Get("chart.kind.Scatter"), UiText.Get("chart.kind.Pie")];
    private static readonly ChartAggregation[] Aggregations = [ChartAggregation.None, ChartAggregation.Sum, ChartAggregation.Count, ChartAggregation.Avg, ChartAggregation.Min, ChartAggregation.Max];
    private static readonly string[] AggregationTexts = [UiText.Get("chart.agg.None"), UiText.Get("chart.agg.Sum"), UiText.Get("chart.agg.Count"), UiText.Get("chart.agg.Avg"), UiText.Get("chart.agg.Min"), UiText.Get("chart.agg.Max")];

    private readonly ChartCanvas _canvas = new() { MinHeight = 120 };
    private readonly ComboBox _kind = Combo("chart.kind");
    private readonly ComboBox _x = Combo("chart.x");
    private readonly ComboBox _aggregation = Combo("chart.aggregation");
    // Plain check boxes in a stack panel, no items binding (AOT trap of P20-27).
    private readonly StackPanel _y = new() { Spacing = 2 };
    private readonly Button _exportSvg = new() { Content = UiText.Get("chart.exportSvg"), HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly Button _exportCsv = new() { Content = UiText.Get("chart.exportCsv"), HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly List<TextBlock> _labels = [];
    private ChartViewModel? _model;
    private IReadOnlyList<string> _columns = Array.Empty<string>();
    private bool _syncing;

    /// <summary>Creates the empty view.</summary>
    public ChartView()
    {
        foreach (var text in KindTexts)
            _kind.Items.Add(text);
        foreach (var text in AggregationTexts)
            _aggregation.Items.Add(text);
        var options = new StackPanel { Spacing = 4, Width = 188, Margin = new Thickness(12, 8, 8, 8) };
        options.Children.Add(Caption("chart.kind"));
        options.Children.Add(_kind);
        options.Children.Add(Caption("chart.x"));
        options.Children.Add(_x);
        options.Children.Add(Caption("chart.y"));
        options.Children.Add(new ScrollViewer { MaxHeight = 160, Content = _y });
        options.Children.Add(Caption("chart.aggregation"));
        options.Children.Add(_aggregation);
        options.Children.Add(new Border { Height = 8 });
        options.Children.Add(_exportSvg);
        options.Children.Add(_exportCsv);
        var strip = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = options };
        Grid.SetColumn(_canvas, 1);
        Content = new Grid { ColumnDefinitions = { new ColumnDefinition { Width = GridLength.Auto }, new ColumnDefinition() }, Children = { strip, _canvas } };
        AutomationProperties.SetName(_canvas, UiText.Get("chart.canvas"));
        Paint();
        ActualThemeChanged += (_, _) => Paint();
        Loaded += (_, _) => Paint();
        _kind.SelectionChanged += (_, _) => Apply();
        _x.SelectionChanged += (_, _) => Apply();
        _aggregation.SelectionChanged += (_, _) => Apply();
        _exportSvg.Click += async (_, _) => await ExportAsync("svg", d => ChartExporter.ToSvg(d, 800, 480, ActualTheme == ElementTheme.Dark));
        _exportCsv.Click += async (_, _) => await ExportAsync("csv", ChartExporter.ToCsv);
    }

    /// <summary>Gets or sets the service that asks where to save an export.</summary>
    public IDialogService? Dialogs { get; set; }

    private static ComboBox Combo(string name)
    {
        var box = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, MinHeight = 28 };
        AutomationProperties.SetName(box, UiText.Get(name));
        return box;
    }

    private TextBlock Caption(string key)
    {
        var text = new TextBlock { Text = UiText.Get(key), FontSize = 11, Margin = new Thickness(0, 6, 0, 0) };
        _labels.Add(text);
        return text;
    }

    private void Paint()
    {
        foreach (var label in _labels)
            label.Foreground = Tokens.Brush(this, "SquillFg3Brush");
    }

    /// <summary>Shows the chart of another result, or nothing when <see langword="null"/>.</summary>
    /// <param name="model">The chart settings and data.</param>
    /// <param name="columns">The names of the result columns, in order.</param>
    public void Attach(ChartViewModel? model, IReadOnlyList<string> columns)
    {
        _model?.PropertyChanged -= OnModelChanged;
        _model = model;
        _columns = columns;
        model?.PropertyChanged += OnModelChanged;
        Sync();
        _canvas.Data = model?.Data;
        if (model is not null)
            _ = model.RefreshAsync();
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ChartViewModel.Data))
            _canvas.Data = _model?.Data;
    }

    // Puts the settings of the model in the controls without feeding them back.
    private void Sync()
    {
        _syncing = true;
        try
        {
            _x.Items.Clear();
            foreach (var name in _columns)
                _x.Items.Add(name);
            _y.Children.Clear();
            if (_model is not { } model)
                return;
            var s = model.Settings;
            _kind.SelectedIndex = Array.IndexOf(Kinds, s.Kind);
            _aggregation.SelectedIndex = Array.IndexOf(Aggregations, s.Aggregation);
            _x.SelectedIndex = s.XColumn;
            for (var i = 0; i < _columns.Count; i++)
            {
                var box = new CheckBox { Content = _columns[i], IsChecked = s.YColumns.Contains(i), MinHeight = 26, Tag = i };
                box.Click += (_, _) => Apply();
                _y.Children.Add(box);
            }
        }
        finally
        {
            _syncing = false;
        }
    }

    private void Apply()
    {
        if (_syncing || _model is null || _kind.SelectedIndex < 0 || _x.SelectedIndex < 0 || _aggregation.SelectedIndex < 0)
            return;
        var ys = _y.Children.OfType<CheckBox>().Where(c => c.IsChecked == true).Select(c => (int)c.Tag).ToArray();
        var kind = Kinds[_kind.SelectedIndex];
        var previous = _model.Settings;
        _model.Settings = previous with { Kind = kind, XColumn = _x.SelectedIndex, YColumns = ys, Aggregation = Aggregations[_aggregation.SelectedIndex] };
    }

    private async Task ExportAsync(string extension, Func<ChartData, string> write)
    {
        if (_model is null || Dialogs is null)
            return;
        var path = await Dialogs.PickSaveFileAsync("chart", extension);
        if (path is not null)
            await File.WriteAllTextAsync(path, write(_model.Data));
    }
}
