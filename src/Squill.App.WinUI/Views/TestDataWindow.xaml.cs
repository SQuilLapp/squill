using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Squill.Presentation.Localization;
using Squill.Presentation.TestData;
using Windows.System;

namespace Squill.App.WinUI.Views;

/// <summary>The test data generator in its own modal window: row count, one row per column (generator, NULL share), a 10-row preview and the run progress, drawn from <see cref="TestDataViewModel"/>.</summary>
public sealed partial class TestDataWindow : Window
{
    private readonly Window _owner;
    private readonly TestDataViewModel _vm;
    private readonly TaskCompletionSource _closed = new();
    private readonly TextBox _rows = new() { Width = 120 };
    private readonly TextBox _seed = new() { Width = 120 };
    private readonly Grid _preview = new() { ColumnSpacing = 16 };
    private readonly StackPanel _formBody = new() { Spacing = 8 };
    private readonly ContentControl _form = new() { IsTabStop = false, HorizontalContentAlignment = HorizontalAlignment.Stretch };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly ProgressBar _progress = new() { Minimum = 0, Maximum = 1, Height = 6 };
    private readonly Button _refresh = new() { Height = 30, MinHeight = 30, Content = UiText.Get("testdata.refresh") };
    private readonly Button _generate = new() { Height = 30, MinHeight = 30, Content = UiText.Get("testdata.generate") };
    private readonly Button _close = new() { Height = 30, MinHeight = 30 };

    /// <summary>Creates the window and places it over the main window.</summary>
    /// <param name="owner">The main window; it stays disabled while this window is open.</param>
    /// <param name="vm">The generator to draw.</param>
    public TestDataWindow(Window owner, TestDataViewModel vm)
    {
        InitializeComponent();
        _owner = owner;
        _vm = vm;
        Title = vm.Title;
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "squill.ico"));
        CaptionBar.Follow(this, Root, (FrameworkElement)owner.Content);
        Build();
        ModalWindow.Place(this, owner, 860, 780, true);
        Root.KeyboardAccelerators.Add(Escape());
        Refresh();
        BuildPreview();
        _vm.PropertyChanged += OnChanged;
        _vm.PreviewRows.CollectionChanged += OnPreviewChanged;
        Closed += (_, _) =>
        {
            _vm.PropertyChanged -= OnChanged;
            _vm.PreviewRows.CollectionChanged -= OnPreviewChanged;
            _owner.Activate();
            _closed.TrySetResult();
        };
    }

    /// <summary>Gets a task that completes when the window is closed.</summary>
    public Task Closure => _closed.Task;

    private KeyboardAccelerator Escape()
    {
        var accelerator = new KeyboardAccelerator { Key = VirtualKey.Escape };
        accelerator.Invoked += (_, e) =>
        {
            e.Handled = true;
            CloseOrCancel();
        };
        return accelerator;
    }

    private void CloseOrCancel()
    {
        if (_vm.IsRunning)
            _vm.Cancel();
        else
            Close();
    }

    private Microsoft.UI.Xaml.Media.Brush Brush(string key) => Tokens.Brush(Root, key);

    private TextBlock Caption(string key) => new() { Text = UiText.Get(key), Foreground = Brush("SquillFg2Brush"), VerticalAlignment = VerticalAlignment.Center };

    private static void Commit(TextBox box, Action<int> set)
    {
        if (int.TryParse(box.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
            set(value);
    }

    private static void Put(Grid grid, FrameworkElement child, int row, int column)
    {
        Grid.SetRow(child, row);
        Grid.SetColumn(child, column);
        grid.Children.Add(child);
    }

    private void Build()
    {
        _rows.Text = _vm.RowCount.ToString(CultureInfo.InvariantCulture);
        _seed.Text = _vm.Seed.ToString(CultureInfo.InvariantCulture);
        _rows.LostFocus += (_, _) => Commit(_rows, v => _vm.RowCount = v);
        _seed.LostFocus += (_, _) =>
        {
            Commit(_seed, v => _vm.Seed = v);
            RefreshPreview();
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_rows, UiText.Get("testdata.rows"));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_seed, UiText.Get("testdata.seed"));

        var options = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        options.Children.Add(Caption("testdata.rows"));
        options.Children.Add(_rows);
        options.Children.Add(Caption("testdata.seed"));
        options.Children.Add(_seed);
        _formBody.Children.Add(options);
        _formBody.Children.Add(BuildColumns());
        _form.Content = _formBody;

        _status.Foreground = Brush("SquillFg2Brush");
        _generate.Style = (Style)Application.Current.Resources["PrimaryButtonStyle"];
        _refresh.Click += (_, _) => RefreshPreview();
        _generate.Click += (_, _) => _ = Generate();
        _close.Click += (_, _) => CloseOrCancel();
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { _refresh, _generate, _close } };

        var connection = new TextBlock { Text = _vm.ConnectionName, FontWeight = FontWeights.SemiBold, Foreground = Brush("SquillFgBrush") };
        var title = new TextBlock { Text = _vm.Title, FontWeight = FontWeights.SemiBold, FontSize = 20, Foreground = Brush("SquillFgBrush") };
        var top = new StackPanel { Spacing = 8, Margin = new Thickness(24, 20, 24, 8), Children = { title, connection, _form } };
        var previewBox = new StackPanel { Spacing = 4, Margin = new Thickness(24, 0, 24, 0) };
        previewBox.Children.Add(Caption("testdata.preview"));
        previewBox.Children.Add(new ScrollViewer { Content = _preview, MaxHeight = 220, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto });
        var footer = new StackPanel { Spacing = 8, Padding = new Thickness(24, 12, 24, 16), Children = { _progress, _status, actions } };

        Root.RowDefinitions.Add(new RowDefinition());
        Root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Root.Children.Add(new ScrollViewer { Content = top });
        Grid.SetRow(previewBox, 1);
        Root.Children.Add(previewBox);
        Grid.SetRow(footer, 2);
        Root.Children.Add(footer);
    }

    private Grid BuildColumns()
    {
        var grid = new Grid { ColumnSpacing = 12, RowSpacing = 4 };
        foreach (var width in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto, GridLength.Auto, GridLength.Auto })
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        string[] heads = ["testdata.col.enabled", "testdata.col.column", "testdata.col.type", "testdata.col.generator", "testdata.col.nullPercent"];
        for (var c = 0; c < heads.Length; c++)
            Put(grid, Caption(heads[c]), 0, c);
        var labels = TestDataViewModel.KindLabels();
        for (var i = 0; i < _vm.Columns.Count; i++)
        {
            var column = _vm.Columns[i];
            var row = i + 1;
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var enabled = new CheckBox { IsChecked = column.Enabled, IsEnabled = !column.IsLocked, MinWidth = 0 };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(enabled, column.Column.Name);
            enabled.Click += (_, _) =>
            {
                column.Enabled = enabled.IsChecked == true;
                RefreshPreview();
            };
            var kind = new ComboBox { Width = 170, IsEnabled = !column.IsLocked };
            foreach (var label in labels)
                kind.Items.Add(label);
            kind.SelectedIndex = (int)column.Kind;
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(kind, column.Column.Name + " " + UiText.Get("testdata.col.generator"));
            kind.SelectionChanged += (_, _) =>
            {
                if (kind.SelectedIndex >= 0)
                {
                    column.Kind = (TestDataKind)kind.SelectedIndex;
                    RefreshPreview();
                }
            };
            var nulls = new TextBox { Width = 64, Text = column.NullPercent.ToString(CultureInfo.InvariantCulture), IsEnabled = column.CanBeNull && !column.IsLocked };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(nulls, column.Column.Name + " " + UiText.Get("testdata.col.nullPercent"));
            nulls.LostFocus += (_, _) =>
            {
                Commit(nulls, v => column.NullPercent = v);
                RefreshPreview();
            };
            Put(grid, enabled, row, 0);
            Put(grid, new TextBlock { Text = column.Column.Name, VerticalAlignment = VerticalAlignment.Center, Foreground = Brush("SquillFgBrush") }, row, 1);
            Put(grid, new TextBlock { Text = column.Column.DataType, VerticalAlignment = VerticalAlignment.Center, Foreground = Brush("SquillFg2Brush") }, row, 2);
            Put(grid, kind, row, 3);
            Put(grid, nulls, row, 4);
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
        _preview.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        for (var c = 0; c < _vm.PreviewHeaders.Count; c++)
        {
            _preview.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Put(_preview, new TextBlock { Text = _vm.PreviewHeaders[c], FontWeight = FontWeights.SemiBold, Foreground = Brush("SquillFgBrush") }, 0, c);
        }

        for (var r = 0; r < _vm.PreviewRows.Count; r++)
        {
            _preview.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var values = _vm.PreviewRows[r];
            for (var c = 0; c < values.Length && c < _vm.PreviewHeaders.Count; c++)
                Put(_preview, new TextBlock { Text = values[c] ?? UiText.Get("designer.colNull"), Opacity = values[c] is null ? 0.5 : 1, Foreground = Brush("SquillFg2Brush") }, r + 1, c);
        }
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e) => Refresh();

    private void Refresh()
    {
        _form.IsEnabled = !_vm.IsRunning;
        _refresh.IsEnabled = !_vm.IsRunning;
        _generate.IsEnabled = !_vm.IsRunning;
        _progress.Visibility = _vm.IsRunning ? Visibility.Visible : Visibility.Collapsed;
        _progress.Value = Math.Min(1, (double)_vm.Inserted / Math.Max(1, _vm.RowCount));
        _status.Text = _vm.Error.Length > 0 ? _vm.Error : _vm.IsRunning ? UiText.Format("testdata.progress", _vm.Inserted, _vm.Rejected) : _vm.Summary;
        _close.Content = UiText.Get(_vm.IsRunning ? "testdata.cancel" : "testdata.close");
    }
}
