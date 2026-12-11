using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using System.Windows.Input;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Squill.App.WinUI.Editors;
using Squill.Core;
using Squill.Core.Data.Compare;
using Squill.Presentation.Compare;
using Squill.Presentation.Editor;
using Squill.Presentation.Localization;
using ColumnDefinition = Microsoft.UI.Xaml.Controls.ColumnDefinition;
using RowDefinition = Microsoft.UI.Xaml.Controls.RowDefinition;

namespace Squill.App.WinUI.Views;

/// <summary>The data compare tab: source and target pickers, the summary strip, the list of differing rows, both rows side by side and the sync script, all built in code from <see cref="DataCompareViewModel"/>.</summary>
public sealed partial class DataCompareView : UserControl
{
    // shortcut: the list is a plain stack, not virtualized; the comparer stops at 10 000 differences, upgrade to a virtualized list if that is too slow.
    private const int MaxListed = 1000;

    private readonly Grid _header = new() { ColumnSpacing = 12, Padding = new Thickness(16, 8, 16, 8) };
    private readonly Border _sourceChip = new() { BorderThickness = new Thickness(3, 1, 1, 1), CornerRadius = new CornerRadius(6) };
    private readonly Border _targetChip = new() { BorderThickness = new Thickness(3, 1, 1, 1), CornerRadius = new CornerRadius(6) };
    private readonly ComboBox _sources = new() { BorderThickness = new Thickness(0), Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent), MinWidth = 130 };
    private readonly ComboBox _targets = new() { BorderThickness = new Thickness(0), Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent), MinWidth = 130 };
    private readonly ComboBox _sourceTables = new() { MinWidth = 130 };
    private readonly ComboBox _targetTables = new() { MinWidth = 130 };
    private readonly Button _swap = new() { Content = "⇄", Padding = new Thickness(10, 6, 10, 6) };
    private readonly TextBlock _sourceLabel = new() { FontSize = 11, FontWeight = FontWeights.SemiBold };
    private readonly TextBlock _targetLabel = new() { FontSize = 11, FontWeight = FontWeights.SemiBold };
    private readonly TextBlock _sourceTableLabel = new() { FontSize = 11, FontWeight = FontWeights.SemiBold };
    private readonly TextBlock _targetTableLabel = new() { FontSize = 11, FontWeight = FontWeights.SemiBold };
    private readonly Button _columns = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly MenuFlyout _columnsMenu = new();
    private readonly Button _compare = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _compared = new() { VerticalAlignment = VerticalAlignment.Center };

    private readonly TextBlock _identical = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly ToggleButton _changed = new() { IsChecked = true };
    private readonly ToggleButton _onlySource = new() { IsChecked = true };
    private readonly ToggleButton _onlyTarget = new() { IsChecked = true };
    private readonly StackPanel _list = new();
    private readonly TextBlock _empty = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, MaxWidth = 420 };
    private readonly Dictionary<DataDifferenceItem, Border> _rows = [];

    private readonly TextBlock _detailKey = new() { FontFamily = (FontFamily)Application.Current.Resources["SquillFontMono"], FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _kindBadge = new() { Padding = new Thickness(6, 1, 6, 1), CornerRadius = new CornerRadius(4), VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _kindText = new() { FontSize = 11, FontWeight = FontWeights.SemiBold };
    private readonly Grid _detail = new() { ColumnSpacing = 1, RowSpacing = 1 };

    private readonly TextBlock _scriptTitle = new() { FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _scriptInfo = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 240 };
    private readonly CheckBox _deletes = new() { MinWidth = 0, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _generate = new();
    private readonly Button _save = new();
    private readonly Button _execute = new();
    private readonly TextBlock _message = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(16, 0, 16, 6), Visibility = Visibility.Collapsed };
    private readonly Border _scriptStripe = new() { Width = 3 };
    private readonly ISqlEditor _script = EditorFactory.Create();

    private DataCompareViewModel? _vm;
    private DataDifferenceItem? _selected;
    private bool _syncing;
    private bool _rebuildQueued;

    /// <summary>Creates the view; set <see cref="ViewModel"/> to draw it.</summary>
    public DataCompareView()
    {
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        VerticalContentAlignment = VerticalAlignment.Stretch;
        ((IEditorControl)_script).IsReadOnly = true;
        _columns.Flyout = _columnsMenu;
        Content = BuildLayout();
        ActualThemeChanged += (_, _) => Paint();
        _sources.SelectionChanged += (_, _) =>
        {
            if (!_syncing && _vm is { } vm && _sources.SelectedIndex >= 0 && _sources.SelectedIndex < vm.Sources.Count)
                vm.Source = vm.Sources[_sources.SelectedIndex];
        };
        _targets.SelectionChanged += (_, _) =>
        {
            if (!_syncing && _vm is { } vm && _targets.SelectedIndex >= 0 && _targets.SelectedIndex < vm.Targets.Count)
                vm.Target = vm.Targets[_targets.SelectedIndex];
        };
        _sourceTables.SelectionChanged += (_, _) =>
        {
            if (!_syncing && _vm is { } vm && _sourceTables.SelectedIndex >= 0 && _sourceTables.SelectedIndex < vm.SourceTables.Count)
                vm.SourceTable = vm.SourceTables[_sourceTables.SelectedIndex];
        };
        _targetTables.SelectionChanged += (_, _) =>
        {
            if (!_syncing && _vm is { } vm && _targetTables.SelectedIndex >= 0 && _targetTables.SelectedIndex < vm.TargetTables.Count)
                vm.TargetTable = vm.TargetTables[_targetTables.SelectedIndex];
        };
        foreach (var chip in (ToggleButton[])[_changed, _onlySource, _onlyTarget])
            chip.Click += (_, _) => RebuildList();
        _deletes.Click += (_, _) => { if (_vm is { } vm) vm.IncludeDeletes = _deletes.IsChecked == true; };
        _compare.Click += (_, _) =>
        {
            if (_vm is { } vm)
                Run(vm.State == CompareState.Comparing ? vm.CancelCompareCommand : vm.CompareCommand);
        };
        Bind(_swap, vm => vm.SwapCommand);
        Bind(_generate, vm => vm.GenerateScriptCommand);
        Bind(_save, vm => vm.SaveAsCommand);
        Bind(_execute, vm => vm.ExecuteScriptCommand);
    }

    /// <summary>Gets or sets the comparison drawn; the view redraws every part.</summary>
    public DataCompareViewModel? ViewModel
    {
        get => _vm;
        set
        {
            if (ReferenceEquals(_vm, value))
                return;
            if (_vm is not null)
            {
                _vm.PropertyChanged -= OnChanged;
                _vm.Items.CollectionChanged -= OnItemsChanged;
                _vm.Columns.CollectionChanged -= OnColumnsChanged;
            }

            _vm = value;
            _selected = null;
            if (_vm is not null)
            {
                _vm.PropertyChanged += OnChanged;
                _vm.Items.CollectionChanged += OnItemsChanged;
                _vm.Columns.CollectionChanged += OnColumnsChanged;
            }

            Texts();
            SyncAll();
        }
    }

    private static void Run(ICommand command)
    {
        if (command.CanExecute(null))
            command.Execute(null);
    }

    private void Bind(Button button, Func<DataCompareViewModel, ICommand> command) =>
        button.Click += (_, _) =>
        {
            if (_vm is { } vm)
                Run(command(vm));
        };

    private Brush Brush(string key) => Tokens.Brush(this, key);

    private void OnItemsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        // Clear and one Add per difference arrive in a burst: rebuild once.
        if (_rebuildQueued)
            return;
        _rebuildQueued = true;
        DispatcherQueue.TryEnqueue(() =>
        {
            _rebuildQueued = false;
            _selected = null;
            RebuildList();
        });
    }

    private void OnColumnsChanged(object? sender, NotifyCollectionChangedEventArgs e) => DispatcherQueue.TryEnqueue(RebuildColumnsMenu);

    private void OnChanged(object? sender, PropertyChangedEventArgs e) =>
        DispatcherQueue.TryEnqueue(() =>
        {
            switch (e.PropertyName)
            {
                case nameof(DataCompareViewModel.Sources):
                case nameof(DataCompareViewModel.Targets):
                case nameof(DataCompareViewModel.Source):
                case nameof(DataCompareViewModel.Target):
                case nameof(DataCompareViewModel.SourceTables):
                case nameof(DataCompareViewModel.TargetTables):
                case nameof(DataCompareViewModel.SourceTable):
                case nameof(DataCompareViewModel.TargetTable):
                    SyncPickers();
                    break;
                case nameof(DataCompareViewModel.Script):
                    SyncScript();
                    break;
                default:
                    SyncChrome();
                    break;
            }
        });

    // ---- layout ----

    private Grid BuildLayout()
    {
        var root = new Grid();
        for (var i = 0; i < 3; i++)
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition());
        BuildHeader();
        root.Children.Add(_header);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Padding = new Thickness(16, 8, 16, 0), Children = { _compare, _columns, _compared } };
        Grid.SetRow(actions, 1);
        root.Children.Add(actions);
        // The chips are wider than a narrow tab (the properties panel may be open): scroll them sideways instead of cutting the last one.
        var strip = new ScrollViewer
        {
            Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Padding = new Thickness(16, 8, 16, 8), Children = { _identical, _changed, _onlySource, _onlyTarget } },
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
        Grid.SetRow(strip, 2);
        root.Children.Add(strip);
        var body = new Grid();
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(240) });
        body.ColumnDefinitions.Add(new ColumnDefinition());
        var scroll = new ScrollViewer { Content = _list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        var center = BuildCenter();
        Grid.SetColumn(center, 1);
        body.Children.Add(scroll);
        body.Children.Add(center);
        Grid.SetRow(body, 3);
        root.Children.Add(body);
        return root;
    }

    private void BuildHeader()
    {
        foreach (var width in (GridLength[])[GridLength.Auto, GridLength.Auto, GridLength.Auto])
            _header.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        _sourceChip.Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { _sources } };
        _targetChip.Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { _targets } };
        var source = new StackPanel { Spacing = 4, Children = { _sourceLabel, _sourceChip, _sourceTableLabel, _sourceTables } };
        var target = new StackPanel { Spacing = 4, Children = { _targetLabel, _targetChip, _targetTableLabel, _targetTables } };
        var swap = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { _swap } };
        Grid.SetColumn(swap, 1);
        Grid.SetColumn(target, 2);
        foreach (var element in (UIElement[])[source, swap, target])
            _header.Children.Add(element);
    }

    private Grid BuildCenter()
    {
        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition());
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        _kindBadge.Child = _kindText;
        grid.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Margin = new Thickness(16, 10, 16, 10), Children = { _detailKey, _kindBadge } });
        var detail = new ScrollViewer { Content = _detail, Margin = new Thickness(16, 0, 16, 8), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto };
        Grid.SetRow(detail, 1);
        grid.Children.Add(detail);
        Grid.SetRow(_empty, 1);
        grid.Children.Add(_empty);
        var script = BuildScript();
        Grid.SetRow(script, 2);
        grid.Children.Add(script);
        return grid;
    }

    private Grid BuildScript()
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.Children.Add(_scriptStripe);
        var column = new Grid();
        for (var i = 0; i < 4; i++)
            column.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        column.RowDefinitions.Add(new RowDefinition());
        var bar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Margin = new Thickness(16, 8, 16, 4), Children = { _scriptTitle, _scriptInfo } };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(16, 0, 16, 0), Children = { _generate, _save, _execute } };
        Grid.SetRow(buttons, 1);
        column.Children.Add(buttons);
        column.Children.Add(bar);
        _deletes.Margin = new Thickness(16, 4, 16, 4);
        Grid.SetRow(_deletes, 2);
        column.Children.Add(_deletes);
        Grid.SetRow(_message, 3);
        column.Children.Add(_message);
        var editor = ((IEditorControl)_script).Control;
        Grid.SetRow(editor, 4);
        column.Children.Add(editor);
        Grid.SetColumn(column, 1);
        grid.Children.Add(column);
        return grid;
    }

    // ---- texts and colors ----

    private void Texts()
    {
        _sourceLabel.Text = UiText.Get("compare.source");
        _targetLabel.Text = UiText.Get("compare.target");
        _sourceTableLabel.Text = _targetTableLabel.Text = UiText.Get("datacompare.table");
        _columns.Content = UiText.Get("datacompare.columns");
        ToolTipService.SetToolTip(_swap, UiText.Get("compare.swap"));
        _scriptTitle.Text = UiText.Get("datacompare.scriptTitle");
        _deletes.Content = UiText.Get("datacompare.includeDeletes");
        _generate.Content = UiText.Get("datacompare.generate");
        _save.Content = UiText.Get("compare.saveSql");
    }

    private void Paint()
    {
        _header.Background = Brush("SquillBgSurfaceBrush");
        _list.Background = Brush("SquillBgSurfaceBrush");
        _compared.Foreground = _identical.Foreground = Brush("SquillFg2Brush");
        foreach (var label in (TextBlock[])[_sourceLabel, _targetLabel, _sourceTableLabel, _targetTableLabel, _scriptTitle, _scriptInfo, _empty])
            label.Foreground = Brush("SquillFg2Brush");
        _detailKey.Foreground = Brush("SquillFgBrush");
        foreach (var chip in (Border[])[_sourceChip, _targetChip])
            chip.Background = Brush("SquillBgRaisedBrush");
        SyncPickers();
        SyncChrome();
        RebuildList();
    }

    private Brush EnvironmentBrush(ConnectionEnvironment environment) =>
        Brush(ChromeFormat.Environment(environment) is var (suffix, _, _) ? $"SquillEnv{suffix}Brush" : "SquillBorderBrush");

    private void PaintChip(ToggleButton chip, string text, string color)
    {
        chip.Content = text;
        chip.Foreground = Brush(color);
        chip.BorderBrush = Brush(color);
        chip.BorderThickness = new Thickness(1);
        chip.CornerRadius = new CornerRadius(14);
        chip.Padding = new Thickness(10, 3, 10, 3);
    }

    private static (string Back, string Fore, string Glyph) KindStyle(RowDifferenceKind kind) => kind switch
    {
        RowDifferenceKind.OnlyInSource => ("SquillCellAddedBrush", "SquillSuccessBrush", "+"),
        RowDifferenceKind.OnlyInTarget => ("SquillCellDeletedBrush", "SquillDangerBrush", "-"),
        _ => ("SquillAccentSoftBrush", "SquillAccentTextBrush", "~"),
    };

    private static string KindText(RowDifferenceKind kind) => UiText.Format(kind switch
    {
        RowDifferenceKind.OnlyInSource => "datacompare.onlySource",
        RowDifferenceKind.OnlyInTarget => "datacompare.onlyTarget",
        _ => "datacompare.changed",
    }, "").Trim();

    // ---- syncing ----

    private void SyncAll()
    {
        Paint();
        RebuildColumnsMenu();
        SyncScript();
    }

    // The combo boxes get plain strings: never a list of objects (the AOT list-binding trap).
    private void SyncPickers()
    {
        if (_vm is not { } vm)
            return;
        _syncing = true;
        Fill(_sources, vm.Sources.Select(e => e.Label), vm.Source is null ? -1 : vm.Sources.ToList().IndexOf(vm.Source));
        Fill(_targets, vm.Targets.Select(e => e.Label), vm.Target is null ? -1 : vm.Targets.ToList().IndexOf(vm.Target));
        Fill(_sourceTables, vm.SourceTables.Select(t => t.Name), vm.SourceTable is null ? -1 : vm.SourceTables.ToList().IndexOf(vm.SourceTable));
        Fill(_targetTables, vm.TargetTables.Select(t => t.Name), vm.TargetTable is null ? -1 : vm.TargetTables.ToList().IndexOf(vm.TargetTable));
        _syncing = false;
        _sourceChip.BorderBrush = vm.Source is { } s ? EnvironmentBrush(s.Environment) : Brush("SquillBorderBrush");
        _targetChip.BorderBrush = vm.Target is { } t ? EnvironmentBrush(t.Environment) : Brush("SquillBorderBrush");
        SyncChrome();
    }

    private static void Fill(ComboBox box, IEnumerable<string> names, int selected)
    {
        box.Items.Clear();
        foreach (var name in names)
            box.Items.Add(name);
        box.SelectedIndex = selected;
    }

    private void RebuildColumnsMenu()
    {
        _columnsMenu.Items.Clear();
        if (_vm is not { } vm)
            return;
        foreach (var column in vm.Columns)
        {
            var item = new ToggleMenuFlyoutItem { Text = column.IsKey ? $"{column.Name} ({UiText.Get("datacompare.keyColumn")})" : column.Name, IsChecked = column.Include, IsEnabled = !column.IsKey };
            item.Click += (_, _) => column.Include = item.IsChecked;
            _columnsMenu.Items.Add(item);
        }
    }

    private void SyncChrome()
    {
        if (_vm is not { } vm)
            return;
        var comparing = vm.State == CompareState.Comparing;
        _compare.Content = UiText.Get(comparing ? "datacompare.cancel" : "datacompare.compare");
        _compare.IsEnabled = comparing || vm.CompareCommand.CanExecute(null);
        _compared.Text = comparing ? UiText.Get("compare.comparing")
            : vm.Summary is not null && vm.State == CompareState.Ready ? vm.Duration.TotalMilliseconds.ToString("0", CultureInfo.InvariantCulture) + " ms" : "";
        var summary = vm.Summary;
        _identical.Text = UiText.Format("datacompare.identical", summary?.Identical ?? 0);
        PaintChip(_changed, "~ " + UiText.Format("datacompare.changed", summary?.Changed ?? 0), "SquillAccentTextBrush");
        PaintChip(_onlySource, "+ " + UiText.Format("datacompare.onlySource", summary?.OnlyInSource ?? 0), "SquillSuccessBrush");
        PaintChip(_onlyTarget, "- " + UiText.Format("datacompare.onlyTarget", summary?.OnlyInTarget ?? 0), "SquillDangerBrush");
        _deletes.IsChecked = vm.IncludeDeletes;
        _scriptInfo.Text = vm.Script.Length > 0 ? UiText.Format("datacompare.scriptInfo", vm.ScriptChangeCount) : UiText.Get("datacompare.scriptEmpty");
        var production = vm.Environment == ConnectionEnvironment.Production;
        _execute.Content = vm.IsExecuting ? UiText.Get("compare.running")
            : production ? UiText.Format("compare.executeIn", UiText.Get("status.production")) : UiText.Get("compare.execute");
        _execute.Background = Brush(production ? "SquillDangerBrush" : "SquillAccentBrush");
        _execute.Foreground = Brush(production ? "SquillOnEnvProdBrush" : "SquillOnAccentBrush");
        _execute.IsEnabled = vm.ExecuteScriptCommand.CanExecute(null);
        _generate.IsEnabled = vm.GenerateScriptCommand.CanExecute(null);
        _save.IsEnabled = vm.SaveAsCommand.CanExecute(null);
        _scriptStripe.Background = EnvironmentBrush(vm.Environment);
        var (text, color) = vm.ExecuteError.Length > 0 ? (vm.ExecuteError, "SquillDangerBrush")
            : vm.ExecuteSummary.Length > 0 ? (vm.ExecuteSummary, "SquillSuccessBrush")
            : vm.FailureText.Length > 0 ? (vm.FailureText, "SquillDangerBrush")
            : vm.KeyProblem.Length > 0 ? (vm.KeyProblem, "SquillDangerBrush")
            : summary is { Truncated: true } ? (UiText.Format("datacompare.truncated", RowComparer.DefaultMaxDifferences), "SquillWarningBrush")
            : ("", "SquillFg2Brush");
        _message.Text = text;
        _message.Foreground = Brush(color);
        _message.Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        _empty.Text = vm.State switch
        {
            CompareState.Ready when vm.Items.Count == 0 => UiText.Get("datacompare.noDifferences"),
            CompareState.Ready => UiText.Get("datacompare.pickItem"),
            _ => UiText.Get("datacompare.pickTables"),
        };
        _empty.Visibility = _selected is null ? Visibility.Visible : Visibility.Collapsed;
    }

    private bool Shown(DataDifferenceItem item) => item.Kind switch
    {
        RowDifferenceKind.OnlyInSource => _onlySource.IsChecked != false,
        RowDifferenceKind.OnlyInTarget => _onlyTarget.IsChecked != false,
        _ => _changed.IsChecked != false,
    };

    private void RebuildList()
    {
        _list.Children.Clear();
        _rows.Clear();
        if (_vm is not { } vm)
            return;
        foreach (var item in vm.Items.Where(Shown).Take(MaxListed))
            _list.Children.Add(Row(item));
        if (_selected is not null && !_rows.ContainsKey(_selected))
            _selected = null;
        SyncSelection();
    }

    private Border Row(DataDifferenceItem item)
    {
        var (_, fore, glyph) = KindStyle(item.Kind);
        var grid = new Grid { ColumnSpacing = 8 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        var mark = new TextBlock { Text = glyph, Foreground = Brush(fore), FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center };
        var text = new StackPanel { Children = { new TextBlock { Text = item.Key, FontFamily = (FontFamily)Application.Current.Resources["SquillFontMono"], TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Brush("SquillFgBrush") } } };
        if (item.Changes.Length > 0)
            text.Children.Add(new TextBlock { Text = item.Changes, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Brush("SquillFg2Brush") });
        Grid.SetColumn(text, 1);
        grid.Children.Add(mark);
        grid.Children.Add(text);
        var border = new Border { Child = grid, Padding = new Thickness(16, 6, 16, 6) };
        border.Tapped += (_, _) =>
        {
            _selected = item;
            SyncSelection();
        };
        _rows[item] = border;
        return border;
    }

    private void SyncSelection()
    {
        foreach (var (item, row) in _rows)
            row.Background = ReferenceEquals(item, _selected) ? Brush("SquillSelectionBrush") : null;
        _detail.Children.Clear();
        _detail.RowDefinitions.Clear();
        _detail.ColumnDefinitions.Clear();
        _detailKey.Text = _selected?.Key ?? "";
        _kindBadge.Visibility = _selected is null ? Visibility.Collapsed : Visibility.Visible;
        if (_selected is { } selected && _vm is { } vm)
        {
            var (back, fore, _) = KindStyle(selected.Kind);
            _kindBadge.Background = Brush(back);
            _kindText.Foreground = Brush(fore);
            _kindText.Text = KindText(selected.Kind);
            BuildDetail(vm, selected);
        }

        SyncChrome();
    }

    private void BuildDetail(DataCompareViewModel vm, DataDifferenceItem item)
    {
        _detail.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _detail.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 120 });
        _detail.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 120 });
        AddCell(0, 0, UiText.Get("datacompare.column"), "SquillBgSurfaceBrush", "SquillFg2Brush", bold: true);
        AddCell(0, 1, UiText.Get("compare.source"), "SquillBgSurfaceBrush", "SquillFg2Brush", bold: true);
        AddCell(0, 2, UiText.Get("compare.target"), "SquillBgSurfaceBrush", "SquillFg2Brush", bold: true);
        var names = vm.ComparedColumns;
        for (var i = 0; i < names.Count; i++)
        {
            var changed = item.Difference.ChangedColumns.Contains(i);
            var back = changed ? "SquillAccentSoftBrush" : "SquillBgRaisedBrush";
            var fore = changed ? "SquillAccentTextBrush" : "SquillFgBrush";
            _detail.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            AddCell(i + 1, 0, i < vm.KeyColumnCount ? $"{names[i]} ({UiText.Get("datacompare.keyColumn")})" : names[i], "SquillBgSurfaceBrush", "SquillFg2Brush", bold: false);
            AddCell(i + 1, 1, item.Difference.Source is { } s ? DataCompareViewModel.Show(s[i]) : "", back, fore, bold: changed);
            AddCell(i + 1, 2, item.Difference.Target is { } t ? DataCompareViewModel.Show(t[i]) : "", back, fore, bold: changed);
        }
    }

    private void AddCell(int row, int column, string text, string back, string fore, bool bold)
    {
        if (_detail.RowDefinitions.Count <= row)
            _detail.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var cell = new Border
        {
            Background = Brush(back),
            Padding = new Thickness(10, 5, 10, 5),
            Child = new TextBlock { Text = text, Foreground = Brush(fore), FontSize = 12, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, FontFamily = (FontFamily)Application.Current.Resources["SquillFontMono"], TextWrapping = TextWrapping.Wrap },
        };
        Grid.SetRow(cell, row);
        Grid.SetColumn(cell, column);
        _detail.Children.Add(cell);
    }

    private void SyncScript()
    {
        if (_vm is not { } vm)
            return;
        _syncing = true;
        if (_script.Text != vm.Script)
            _script.Text = vm.Script;
        if (vm.Source is { } source)
            _script.SetDialect(source.Dialect);
        _syncing = false;
        SyncChrome();
    }
}
