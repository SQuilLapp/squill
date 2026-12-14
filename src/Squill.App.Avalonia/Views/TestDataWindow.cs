using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Squill.Presentation.Localization;
using Squill.Presentation.TestData;

namespace Squill.App.Avalonia.Views;

/// <summary>The test data generator: row count, one row per column (generator, NULL share), a 10-row preview and the run progress, drawn from <see cref="TestDataViewModel"/>.</summary>
internal sealed class TestDataWindow : Window
{
    private readonly TestDataViewModel _vm;
    private readonly TextBox _rows = new() { Width = 120 };
    private readonly TextBox _seed = new() { Width = 120 };
    private readonly Grid _preview = new() { ColumnSpacing = 16 };
    private readonly Grid _form = new() { RowDefinitions = new RowDefinitions("Auto,*"), RowSpacing = 8 };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly ProgressBar _progress = new() { Minimum = 0, Maximum = 1 };
    private readonly Button _refresh = new() { Content = UiText.Get("testdata.refresh") };
    private readonly Button _generate = new() { Content = UiText.Get("testdata.generate"), Classes = { "primary" } };
    private readonly Button _close = new();

    /// <summary>Creates the window.</summary>
    /// <param name="vm">The generator to draw.</param>
    public TestDataWindow(TestDataViewModel vm)
    {
        _vm = vm;
        Title = vm.Title;
        Width = 820;
        Height = 780;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        this.Paint(BackgroundProperty, "SquillBgBaseBrush");

        _rows.Text = vm.RowCount.ToString(CultureInfo.InvariantCulture);
        _seed.Text = vm.Seed.ToString(CultureInfo.InvariantCulture);
        _rows.LostFocus += (_, _) => Commit(_rows, v => vm.RowCount = v);
        _seed.LostFocus += (_, _) =>
        {
            Commit(_seed, v => vm.Seed = v);
            RefreshPreview();
        };
        global::Avalonia.Automation.AutomationProperties.SetName(_rows, UiText.Get("testdata.rows"));
        global::Avalonia.Automation.AutomationProperties.SetName(_seed, UiText.Get("testdata.seed"));

        var options = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        options.Children.Add(Caption("testdata.rows"));
        options.Children.Add(_rows);
        options.Children.Add(Caption("testdata.seed"));
        options.Children.Add(_seed);
        Add(_form, 0, options);
        Add(_form, 1, new ScrollViewer { Content = BuildColumns(), VerticalScrollBarVisibility = ScrollBarVisibility.Auto });

        _refresh.Click += (_, _) => RefreshPreview();
        _generate.Click += (_, _) => _ = Generate();
        _close.Click += (_, _) =>
        {
            if (_vm.IsRunning)
                _vm.Cancel();
            else
                Close();
        };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { _refresh, _generate, _close } };

        var grid = new Grid { Margin = new Thickness(16), RowDefinitions = new RowDefinitions("Auto,*,Auto,200,Auto,Auto,Auto"), RowSpacing = 8 };
        Add(grid, 0, new TextBlock { Text = vm.ConnectionName, FontWeight = FontWeight.SemiBold });
        Add(grid, 1, _form);
        Add(grid, 2, Caption("testdata.preview"));
        Add(grid, 3, new ScrollViewer { Content = _preview, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Add(grid, 4, _progress);
        Add(grid, 5, _status);
        Add(grid, 6, buttons);
        Content = grid;

        Refresh();
        BuildPreview();
        vm.PropertyChanged += OnChanged;
        vm.PreviewRows.CollectionChanged += OnPreviewChanged;
        Closed += (_, _) =>
        {
            vm.PropertyChanged -= OnChanged;
            vm.PreviewRows.CollectionChanged -= OnPreviewChanged;
        };
    }

    /// <summary>Shows the window over another one.</summary>
    /// <param name="owner">The window that owns the dialog.</param>
    /// <param name="vm">The generator to draw.</param>
    /// <returns>A task that completes when the window is closed.</returns>
    public static async Task ShowAsync(Window owner, TestDataViewModel vm) => await new TestDataWindow(vm).ShowDialog(owner);

    private static void Add(Grid grid, int row, Control child)
    {
        Grid.SetRow(child, row);
        grid.Children.Add(child);
    }

    private static void Put(Grid grid, int row, int column, Control child)
    {
        Grid.SetRow(child, row);
        Grid.SetColumn(child, column);
        grid.Children.Add(child);
    }

    private static TextBlock Caption(string key) => new TextBlock { Text = UiText.Get(key), VerticalAlignment = VerticalAlignment.Center }.Paint(TextBlock.ForegroundProperty, "SquillFg2Brush");

    private static void Commit(TextBox box, Action<int> set)
    {
        if (int.TryParse(box.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
            set(value);
    }

    private Grid BuildColumns()
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto,Auto"), ColumnSpacing = 12, RowSpacing = 4 };
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        string[] heads = ["testdata.col.enabled", "testdata.col.column", "testdata.col.type", "testdata.col.generator", "testdata.col.nullPercent"];
        for (var c = 0; c < heads.Length; c++)
            Put(grid, 0, c, Caption(heads[c]));
        var labels = TestDataViewModel.KindLabels();
        for (var i = 0; i < _vm.Columns.Count; i++)
        {
            var column = _vm.Columns[i];
            var row = i + 1;
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var enabled = new CheckBox { IsChecked = column.Enabled, IsEnabled = !column.IsLocked };
            global::Avalonia.Automation.AutomationProperties.SetName(enabled, column.Column.Name);
            enabled.IsCheckedChanged += (_, _) =>
            {
                column.Enabled = enabled.IsChecked == true;
                RefreshPreview();
            };
            var kind = new ComboBox { Width = 170, IsEnabled = !column.IsLocked };
            foreach (var label in labels)
                kind.Items.Add(label);
            kind.SelectedIndex = (int)column.Kind;
            global::Avalonia.Automation.AutomationProperties.SetName(kind, column.Column.Name + " " + UiText.Get("testdata.col.generator"));
            kind.SelectionChanged += (_, _) =>
            {
                if (kind.SelectedIndex >= 0)
                {
                    column.Kind = (TestDataKind)kind.SelectedIndex;
                    RefreshPreview();
                }
            };
            var nulls = new TextBox { Width = 64, Text = column.NullPercent.ToString(CultureInfo.InvariantCulture), IsEnabled = column.CanBeNull && !column.IsLocked };
            global::Avalonia.Automation.AutomationProperties.SetName(nulls, column.Column.Name + " " + UiText.Get("testdata.col.nullPercent"));
            nulls.LostFocus += (_, _) =>
            {
                Commit(nulls, v => column.NullPercent = v);
                RefreshPreview();
            };
            Put(grid, row, 0, enabled);
            Put(grid, row, 1, new TextBlock { Text = column.Column.Name, VerticalAlignment = VerticalAlignment.Center }.Paint(TextBlock.ForegroundProperty, "SquillFgBrush"));
            Put(grid, row, 2, new TextBlock { Text = column.Column.DataType, VerticalAlignment = VerticalAlignment.Center }.Paint(TextBlock.ForegroundProperty, "SquillFg2Brush"));
            Put(grid, row, 3, kind);
            Put(grid, row, 4, nulls);
        }

        return grid;
    }

    private void RefreshPreview()
    {
        if (!_vm.IsRunning)
            _ = _vm.RefreshPreviewAsync();
    }

    private async Task Generate()
    {
        Commit(_rows, v => _vm.RowCount = v);
        Commit(_seed, v => _vm.Seed = v);
        await _vm.GenerateAsync();
    }

    private void OnPreviewChanged(object? sender, NotifyCollectionChangedEventArgs e) => BuildPreview();

    private void BuildPreview()
    {
        _preview.Children.Clear();
        _preview.RowDefinitions.Clear();
        _preview.ColumnDefinitions.Clear();
        _preview.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        for (var c = 0; c < _vm.PreviewHeaders.Count; c++)
        {
            _preview.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
            Put(_preview, 0, c, new TextBlock { Text = _vm.PreviewHeaders[c], FontWeight = FontWeight.SemiBold }.Paint(TextBlock.ForegroundProperty, "SquillFgBrush"));
        }

        for (var r = 0; r < _vm.PreviewRows.Count; r++)
        {
            _preview.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var values = _vm.PreviewRows[r];
            for (var c = 0; c < values.Length && c < _vm.PreviewHeaders.Count; c++)
                Put(_preview, r + 1, c, new TextBlock { Text = values[c] ?? UiText.Get("designer.colNull"), Classes = { "mono" }, Opacity = values[c] is null ? 0.5 : 1 }.Paint(TextBlock.ForegroundProperty, "SquillFg2Brush"));
        }
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e) => Refresh();

    private void Refresh()
    {
        _form.IsEnabled = !_vm.IsRunning;
        _refresh.IsEnabled = !_vm.IsRunning;
        _generate.IsEnabled = !_vm.IsRunning;
        _progress.IsVisible = _vm.IsRunning;
        _progress.Value = Math.Min(1, (double)_vm.Inserted / Math.Max(1, _vm.RowCount));
        _status.Text = _vm.Error.Length > 0 ? _vm.Error : _vm.IsRunning ? UiText.Format("testdata.progress", _vm.Inserted, _vm.Rejected) : _vm.Summary;
        _close.Content = UiText.Get(_vm.IsRunning ? "testdata.cancel" : "testdata.close");
    }
}
