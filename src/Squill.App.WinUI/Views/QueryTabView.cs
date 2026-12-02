using System.Collections.Specialized;
using System.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Squill.App.WinUI.Controls;
using Squill.App.WinUI.Editors;
using ConnectionEnvironment = Squill.Core.ConnectionEnvironment;
using Squill.Core.Editing;
using Squill.Core.Transactions;
using Squill.Presentation.Sessions;
using Squill.Presentation.Editing;
using Windows.System;
using Squill.Presentation;
using Squill.Presentation.Localization;
using Squill.Presentation.Panels;
using Squill.Presentation.Query;
using Squill.Presentation.Results;
using Squill.Presentation.Results.Charts;

namespace Squill.App.WinUI.Views;

/// <summary>The editor of a query tab above its result.</summary>
public sealed partial class QueryTabView : UserControl
{
    private Border? _toolbarBorder;
    private readonly Border _editorHost = new() { Background = Brush("SquillBgBaseBrush") };
    private readonly ParametersPanel _parameters = new();
    private readonly DiskConflictBar _conflict = new();
    private readonly Border _envStripe = new() { Width = 3, Visibility = Visibility.Collapsed };
    private readonly Button _run = new() { Style = Res("PrimaryButtonStyle"), Height = 28, MinHeight = 28 };
    private readonly SplitButton _script = new() { Height = 28, MinHeight = 28 };
    private readonly ScriptReportView _report = new() { Visibility = Visibility.Collapsed };
    private readonly Button _explain = new() { Height = 28, MinHeight = 28 };
    private readonly Button _analyze = new() { Height = 28, MinHeight = 28 };
    private readonly Button _autoRefresh = new() { Style = Res("GhostButtonStyle"), Height = 28, MinHeight = 28, Padding = new Thickness(8, 0, 8, 0) };
    private GridViewMemo? _viewMemo;
    private bool _gridHadFocus;
    private readonly Button _stop = new() { Height = 28, MinHeight = 28, Content = UiText.Get("editor.stop") };
    private readonly Button _modeAuto = new() { Style = Res("VariantButtonStyle"), MinWidth = 0, Height = 28, MinHeight = 28, Padding = new Thickness(10, 0, 10, 0), CornerRadius = new CornerRadius(6, 0, 0, 6), Content = UiText.Get("tx.mode.auto") };
    private readonly Button _modeManual = new() { Style = Res("VariantButtonStyle"), MinWidth = 0, Height = 28, MinHeight = 28, Padding = new Thickness(10, 0, 10, 0), Margin = new Thickness(-1, 0, 0, 0), CornerRadius = new CornerRadius(0, 6, 6, 0), Content = UiText.Get("tx.mode.manual") };
    private readonly Border _pill = new() { Height = 24, Padding = new Thickness(10, 0, 10, 0), CornerRadius = new CornerRadius(12), Visibility = Visibility.Collapsed, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _pillText = new() { VerticalAlignment = VerticalAlignment.Center, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, FontSize = 12 };
    private readonly Button _txCommit = new() { Style = Res("OutlineSuccessButtonStyle"), Height = 28, MinHeight = 28, Visibility = Visibility.Collapsed };
    private readonly Button _txRollback = new() { Style = Res("OutlineDangerButtonStyle"), Height = 28, MinHeight = 28, Visibility = Visibility.Collapsed };
    private readonly Border _toolbarSeparator = new() { Width = 1, Height = 18, Margin = new Thickness(4, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly List<FrameworkElement> _chips = [];
    private readonly List<FrameworkElement> _txChips = [];
    private readonly List<FrameworkElement> _txIcons = [];
    private readonly List<FrameworkElement> _txLabels = [];
    private StackPanel _toolbarLeft = null!;
    private StackPanel _toolbarRight = null!;
    private Grid _toolbarRow = null!;
    private SessionTransaction? _transaction;
    private readonly Button _format = new() { Style = Res("IconButtonStyle") };
    private readonly Button _historyToggle = new() { Style = Res("IconButtonStyle") };
    private readonly Border _sidePanel = new() { Width = 264, Visibility = Visibility.Collapsed, BorderThickness = new Thickness(1, 0, 0, 0) };
    private readonly HistoryView _historyPanel = new();
    private readonly SnippetsView _snippetsPanel = new();
    private readonly Button _historyTab = new();
    private readonly Button _snippetsTab = new();
    private readonly Border _historyTabBar = new() { BorderThickness = new Thickness(0, 0, 0, 2) };
    private readonly Border _snippetsTabBar = new() { BorderThickness = new Thickness(0, 0, 0, 2) };
    private readonly DataGridView _grid = new();
    private readonly CellPreviewPanel _preview = new();
    private readonly BusyOverlay _busy = new();
    private readonly TextBlock _message = new() { Margin = new Thickness(12), TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true, Foreground = Brush("SquillFgBrush"), Visibility = Visibility.Collapsed };
    private readonly TextBlock _empty = new() { Margin = new Thickness(12), Text = UiText.Get("results.empty"), Foreground = Brush("SquillFg3Brush") };
    private readonly ProgressBar _progress = new() { IsIndeterminate = true, Height = 2, Visibility = Visibility.Collapsed };
    private readonly StackPanel _resultTabs = new() { Orientation = Orientation.Horizontal, Spacing = 2 };
    private readonly Button _exportButton = new() { Height = 26, MinHeight = 26, Padding = new Thickness(10, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly MenuFlyoutItem _exportTitle = new() { IsEnabled = false };
    private readonly MenuFlyoutItem _exportCsv = new() { Text = "CSV", KeyboardAcceleratorTextOverride = UiText.Get("results.exportCsvDetail") };
    private readonly MenuFlyoutItem _exportJson = new() { Text = "JSON", KeyboardAcceleratorTextOverride = UiText.Get("results.exportJsonDetail") };
    private readonly Dictionary<ResultViewModel, (Button Button, TextBlock Count)> _resultButtons = [];
    private readonly Button _addRow = new() { Style = Res("IconButtonStyle"), Width = 26, Height = 26 };
    private readonly Button _deleteRows = new() { Style = Res("IconButtonStyle"), Width = 26, Height = 26 };
    private readonly Button _revertRows = new() { Style = Res("IconButtonStyle"), Width = 26, Height = 26 };
    private readonly StackPanel _rowTools = new() { Orientation = Orientation.Horizontal, Spacing = 2, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
    private readonly Button _previewSql = new() { Height = 26, MinHeight = 26, Content = UiText.Get("results.previewSql") };
    private readonly Button _commit = new() { Style = Res("PrimaryButtonStyle"), Height = 26, MinHeight = 26, Content = UiText.Get("results.commit") };
    private readonly Button _discard = new() { Height = 26, MinHeight = 26, Content = UiText.Get("results.cancel") };
    private readonly TextBlock _editStatus = new() { VerticalAlignment = VerticalAlignment.Center, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };
    private readonly TextBlock _editDetail = new() { VerticalAlignment = VerticalAlignment.Center, FontSize = 12, Foreground = Brush("SquillFg2Brush") };
    private readonly StackPanel _marker = new() { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
    private readonly TextBlock _markerText = new() { FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
    private readonly FilterBar _filterBar = new();
    private readonly Border _footer = new() { Height = 26, Padding = new Thickness(12, 0, 12, 0), Visibility = Visibility.Collapsed, BorderThickness = new Thickness(0, 1, 0, 0), Background = Brush("SquillBgSurfaceBrush"), BorderBrush = Brush("SquillBorderSubtleBrush") };
    private readonly TextBlock _footerText = new() { FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Foreground = Brush("SquillFg2Brush") };
    private readonly Button _issuesButton = new() { Visibility = Visibility.Collapsed, Foreground = Brush("SquillDangerBrush") };
    private readonly ListView _issueList = new() { MaxHeight = 240, SelectionMode = ListViewSelectionMode.None, IsItemClickEnabled = true };
    private readonly Border _editBar = new() { Height = 36, Padding = new Thickness(12, 0, 12, 0), Visibility = Visibility.Collapsed, BorderThickness = new Thickness(0, 0, 0, 1), Background = Brush("SquillInfoSoftBrush"), BorderBrush = Brush("SquillBorderSubtleBrush") };
    private readonly List<(FrameworkElement Icon, string Brush)> _icons = [];
    private readonly Grid _results = new() { Background = Brush("SquillBgBaseBrush") };
    private Border? _resultsHeader;
    private (string Text, bool Editable)? _markerLook;
    private ResultEditorViewModel? _editor;
    private QueryTabViewModel? _tab;
    private ResultViewModel? _result;
    private bool _chartOn;
    private RowTextFormat _lastCopyFormat = RowTextFormat.Csv;
    private ResultViewState? _viewState;
    private readonly ColumnMenu _columnMenu = new();
    private readonly GeometryViewer _mapViewer = new();
    private readonly ChartView _chartView = new() { Visibility = Visibility.Collapsed };
    private readonly ToggleButton _showGrid = new() { Content = UiText.Get("chart.grid"), Height = 26, MinHeight = 26, Padding = new Thickness(10, 0, 10, 0), IsChecked = true };
    private readonly ToggleButton _showChart = new() { Content = UiText.Get("chart.chart"), Height = 26, MinHeight = 26, Padding = new Thickness(10, 0, 10, 0) };
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<IGridDataSource, ChartViewModel> _charts = [];
    private readonly TextBlock _mapTitle = new() { FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly Border _mapHost = new() { Visibility = Visibility.Collapsed, BorderThickness = new Thickness(0, 1, 0, 0) };

    /// <summary>Creates the view.</summary>
    public QueryTabView()
    {
        var splitter = new Splitter(false) { ResizeBefore = true };
        var toolbar = BuildToolbar();
        var editor = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition { Width = new GridLength(3) }, new ColumnDefinition() },
            RowDefinitions = { new RowDefinition(), new RowDefinition { Height = GridLength.Auto } },
        };
        Grid.SetColumn(_editorHost, 1);
        var below = new StackPanel { Children = { _conflict, _parameters } };
        Grid.SetRow(below, 1);
        Grid.SetColumnSpan(below, 2);
        editor.Children.Add(below);
        _editorHost.PreviewKeyDown += OnEditorPreviewKeyDown;
        editor.Children.Add(_envStripe);
        editor.Children.Add(_editorHost);
        Grid.SetRow(editor, 1);
        var results = _results;
        results.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        results.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        results.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        results.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        results.RowDefinitions.Add(new RowDefinition());
        results.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var strip = BuildResultsHeader();
        _exportCsv.Click += (_, _) => Export(new CsvResultExporter());
        _exportJson.Click += (_, _) => Export(new JsonResultExporter());
        _issuesButton.Flyout = new Flyout { Content = _issueList };
        _issueList.ItemClick += OnIssueClicked;
        _addRow.Click += (_, _) => _result?.EditController?.AddRow();
        _deleteRows.Click += (_, _) => _result?.EditController?.DeleteSelectedRows();
        _revertRows.Click += (_, _) => _result?.EditController?.RevertSelectedRows();
        _editBar.Child = BuildBanner();
        var save = new KeyboardAccelerator { Key = VirtualKey.S, Modifiers = VirtualKeyModifiers.Control };
        save.Invoked += (_, e) =>
        {
            _result?.Editor?.CommitCommand.Execute(null);
            e.Handled = true;
        };
        results.KeyboardAccelerators.Add(save);
        var find = new KeyboardAccelerator { Key = VirtualKey.F, Modifiers = VirtualKeyModifiers.Control };
        find.Invoked += (_, e) =>
        {
            _filterBar.FocusSearch();
            e.Handled = true;
        };
        results.KeyboardAccelerators.Add(find);
        _grid.Canvas.ColumnMenuRequested += OnColumnMenuRequested;
        _grid.Canvas.BodyMenuRequested += OnBodyMenuRequested;
        _grid.Canvas.ForeignKeyRequested += (_, _) => OnForeignKeyKey();
        _grid.Canvas.CopyAgainRequested += (_, _) => _result?.CopyAsCommand.Execute(_lastCopyFormat);
        _grid.Canvas.ColumnSortRequested += (_, e) => _viewState?.ToggleSort(e.Column);
        Grid.SetRow(_filterBar, 1);
        Grid.SetRow(_editBar, 2);
        Grid.SetRow(_progress, 3);
        Grid.SetRow(_footer, 5);
        _footer.Child = _footerText;
        results.Children.Add(strip);
        results.Children.Add(_filterBar);
        results.Children.Add(_editBar);
        results.Children.Add(_progress);
        results.Children.Add(_footer);
        var body = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(), new ColumnDefinition { Width = GridLength.Auto }, new ColumnDefinition { Width = new GridLength(340), MaxWidth = 0 } },
            Children = { _grid, _chartView, _message, _report, _empty },
        };
        var previewSplitter = new Splitter(true) { ResizeBefore = false, Visibility = Visibility.Collapsed };
        Grid.SetColumn(previewSplitter, 1);
        Grid.SetColumn(_preview, 2);
        body.Children.Add(previewSplitter);
        body.Children.Add(_preview);
        var mapClose = new Button { Height = 26, MinHeight = 26, Content = UiText.Get("preview.close") };
        mapClose.Click += (_, _) => CloseColumnMap();
        Grid.SetColumn(mapClose, 1);
        var mapHeader = new Grid { Margin = new Thickness(12, 6, 6, 6), ColumnDefinitions = { new ColumnDefinition(), new ColumnDefinition { Width = GridLength.Auto } }, Children = { _mapTitle, mapClose } };
        Grid.SetRow(_mapViewer, 1);
        _mapHost.Child = new Grid { RowDefinitions = { new RowDefinition { Height = GridLength.Auto }, new RowDefinition() }, Children = { mapHeader, _mapViewer } };
        _mapHost.Background = Brush("SquillBgSurfaceBrush");
        _mapHost.BorderBrush = Brush("SquillBorderSubtleBrush");
        Grid.SetColumnSpan(_mapHost, 3);
        body.Children.Add(_mapHost);
        Grid.SetColumnSpan(_busy, 3);
        body.Children.Add(_busy);
        _grid.BusyChanged += OnBusyChanged;
        _preview.BusyChanged += OnBusyChanged;
        // A closed pane gives its whole column back (the width the user dragged stays in Width, only the limits change).
        _preview.OpenChanged += (_, open) =>
        {
            previewSplitter.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            body.ColumnDefinitions[2].MinWidth = open ? 160 : 0;
            body.ColumnDefinitions[2].MaxWidth = open ? double.PositiveInfinity : 0;
        };
        Grid.SetRow(body, 4);
        results.Children.Add(body);

        var main = new Grid();
        main.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        main.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        main.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        main.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Grid.SetRow(splitter, 2);
        Grid.SetRow(results, 3);
        main.Children.Add(toolbar);
        main.Children.Add(editor);
        main.Children.Add(splitter);
        main.Children.Add(results);

        var root = new Grid();
        root.ColumnDefinitions.Add(new ColumnDefinition());
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var side = BuildSidePanel();
        Grid.SetColumn(side, 1);
        root.Children.Add(main);
        root.Children.Add(side);
        Content = root;
        Visibility = Visibility.Collapsed;
        Loaded += (_, _) => PaintResults();
        ActualThemeChanged += (_, _) => PaintResults();
    }

    private Border BuildResultsHeader()
    {
        SetIcon(_addRow, "SquillIconPlus", "results.addRow");
        SetIcon(_deleteRows, "SquillIconTrash", "results.deleteRows");
        SetIcon(_revertRows, "SquillIconUndo", "results.revertRows");
        foreach (var tool in new UIElement[] { _addRow, _deleteRows, _revertRows })
            _rowTools.Children.Add(tool);
        _exportButton.Content = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Children =
            {
                new TextBlock { Text = UiText.Get("results.export"), VerticalAlignment = VerticalAlignment.Center },
                Track(Icons.Create("SquillIconCollapse", 10, Brush("SquillFg2Brush")), "SquillFg2Brush"),
            },
        };
        var menu = new MenuFlyout { Placement = FlyoutPlacementMode.BottomEdgeAlignedRight };
        menu.Items.Add(_exportTitle);
        menu.Items.Add(_exportCsv);
        menu.Items.Add(_exportJson);
        _exportButton.Flyout = menu;
        _marker.Children.Add(_markerText);
        _showGrid.Click += (_, _) => SetChartMode(false);
        _showChart.Click += (_, _) => SetChartMode(true);
        var viewToggle = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, Children = { _showGrid, _showChart } };
        var tools = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center, Children = { viewToggle, _rowTools, _exportButton } };
        Grid.SetColumn(_marker, 1);
        Grid.SetColumn(tools, 2);
        var row = new Grid { ColumnDefinitions = { new ColumnDefinition(), new ColumnDefinition { Width = GridLength.Auto }, new ColumnDefinition { Width = GridLength.Auto } } };
        row.Children.Add(new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalAlignment = VerticalAlignment.Center, Content = _resultTabs });
        row.Children.Add(_marker);
        row.Children.Add(tools);
        return _resultsHeader = new Border { Height = 32, Padding = new Thickness(8, 0, 8, 0), BorderThickness = new Thickness(0, 0, 0, 1), BorderBrush = Brush("SquillBorderSubtleBrush"), Background = Brush("SquillBgBaseBrush"), Child = row };
    }

    private void SetIcon(Button button, string icon, string tooltipKey)
    {
        button.Content = Track(Icons.Create(icon, 14, Brush("SquillFg2Brush")), "SquillFg2Brush");
        ToolTipService.SetToolTip(button, UiText.Get(tooltipKey));
    }

    private Grid BuildBanner()
    {
        _issuesButton.Style = Res("GhostButtonStyle");
        _issuesButton.Height = 26;
        _issuesButton.MinHeight = 26;
        var left = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { Track(Icons.Create("SquillIconPencil", 14, Brush("SquillInfoBrush")), "SquillInfoBrush"), _editStatus, _editDetail },
        };
        var right = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center, Children = { _issuesButton, _previewSql, _discard, _commit } };
        Grid.SetColumn(right, 1);
        return new Grid { ColumnDefinitions = { new ColumnDefinition(), new ColumnDefinition { Width = GridLength.Auto } }, Children = { left, right } };
    }

    private FrameworkElement Track(FrameworkElement icon, string brush)
    {
        _icons.Add((icon, brush));
        return icon;
    }

    /// <summary>Paints what code builds by hand with the brushes of the theme the view is shown in.</summary>
    private void PaintResults()
    {
        _results.Background = ThemeBrush("SquillBgBaseBrush");
        _editorHost.Background = ThemeBrush("SquillBgBaseBrush");
        if (_toolbarBorder is not null)
        {
            _toolbarBorder.Background = ThemeBrush("SquillBgBaseBrush");
            _toolbarBorder.BorderBrush = ThemeBrush("SquillBorderSubtleBrush");
        }

        _message.Foreground = ThemeBrush("SquillFgBrush");
        _empty.Foreground = ThemeBrush("SquillFg3Brush");
        _issuesButton.Foreground = ThemeBrush("SquillDangerBrush");
        _sidePanel.Background = ThemeBrush("SquillBgSurfaceBrush");
        _sidePanel.BorderBrush = ThemeBrush("SquillBorderSubtleBrush");
        _format.Content = Icons.Create("SquillIconFormat", 14, ThemeBrush("SquillFg2Brush"));
        _historyToggle.Content = Icons.Create("SquillIconHistory", 14, ThemeBrush("SquillFg2Brush"));
        ShowAutoRefresh();
        _parameters.Paint();
        _conflict.Paint();
        _resultsHeader!.BorderBrush = ThemeBrush("SquillBorderSubtleBrush");
        _resultsHeader.Background = ThemeBrush("SquillBgBaseBrush");
        _editBar.Background = ThemeBrush("SquillInfoSoftBrush");
        _editBar.BorderBrush = ThemeBrush("SquillBorderSubtleBrush");
        _editDetail.Foreground = ThemeBrush("SquillFg2Brush");
        _footer.Background = ThemeBrush("SquillBgSurfaceBrush");
        _footer.BorderBrush = ThemeBrush("SquillBorderSubtleBrush");
        _footerText.Foreground = ThemeBrush("SquillFg2Brush");
        foreach (var (icon, brush) in _icons)
            Icons.SetStroke(icon, ThemeBrush(brush));
        foreach (var (_, count) in _resultButtons.Values)
            count.Foreground = ThemeBrush("SquillFg3Brush");

        ShowActiveTab();
        ShowMarker();
        ShowTransaction();
    }

    private Microsoft.UI.Xaml.Media.Brush ThemeBrush(string key) => Tokens.Brush(this, key);

    private void ShowActiveTab()
    {
        foreach (var (candidate, (button, _)) in _resultButtons)
            button.Background = candidate == _result ? ThemeBrush("SquillBgActiveBrush") : new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent);
    }

    private void ShowMarker()
    {
        _marker.Visibility = _markerLook is null ? Visibility.Collapsed : Visibility.Visible;
        if (_markerLook is not { } shown)
            return;
        _markerText.Text = shown.Text;
        var brush = ThemeBrush(shown.Editable ? "SquillSuccessBrush" : "SquillFg3Brush");
        _markerText.Foreground = brush;
        if (_marker.Children.Count > 1)
            _marker.Children.RemoveAt(0);
        _marker.Children.Insert(0, Icons.Create(shown.Editable ? "SquillIconPencil" : "SquillIconLock", 12, brush));
    }

    private void Export(IResultExporter exporter)
    {
        ((MenuFlyout)_exportButton.Flyout).Hide();
        _tab?.SelectedResult?.ExportCommand.Execute(exporter);
    }

    private Border BuildToolbar()
    {
        _run.Content = ButtonLabel(UiText.Get("editor.run"), UiText.Get("editor.runShortcut"), chip: false);
        _script.Content = ButtonLabel(UiText.Get("editor.script"), UiText.Get("editor.scriptShortcut"), chip: true);
        _explain.Content = UiText.Get("plan.action.explain");
        _analyze.Content = ButtonLabel(UiText.Get("plan.action.analyze"), UiText.Get("plan.analyzeShortcut"), chip: true);
        _format.Content = Icons.Create("SquillIconFormat", 14, Brush("SquillFg2Brush"));
        _historyToggle.Content = Icons.Create("SquillIconHistory", 14, Brush("SquillFg2Brush"));
        ToolTipService.SetToolTip(_format, UiText.Get("menu.format"));
        ToolTipService.SetToolTip(_historyToggle, UiText.Get("editor.history"));
        _historyToggle.Click += (_, _) => ToggleSidePanel();
        _txCommit.Content = TransactionLabel("SquillIconCheck", "SquillSuccessBrush", UiText.Get("tx.button.commit"), QueryTabViewModel.CommitShortcut);
        _txRollback.Content = TransactionLabel("SquillIconUndo", "SquillDangerBrush", UiText.Get("tx.button.rollback"), QueryTabViewModel.RollbackShortcut);
        ToolTipService.SetToolTip(_txCommit, UiText.Get("tx.tooltip.commit"));
        ToolTipService.SetToolTip(_txRollback, UiText.Get("tx.tooltip.rollback"));
        _pill.Child = _pillText;
        _modeAuto.Click += OnModeClicked;
        _modeManual.Click += OnModeClicked;
        var mode = new StackPanel { Orientation = Orientation.Horizontal, Children = { _modeAuto, _modeManual } };
        var left = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center, Children = { _run, _script, _explain, _analyze, _autoRefresh, _stop, _toolbarSeparator, mode, _pill, _txCommit, _txRollback } };
        var right = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center, Children = { _format, _historyToggle } };
        Grid.SetColumn(right, 1);
        var row = new Grid { ColumnDefinitions = { new ColumnDefinition(), new ColumnDefinition { Width = GridLength.Auto } }, Children = { left, right } };
        _toolbarLeft = left;
        _toolbarRight = right;
        _toolbarRow = row;
        row.SizeChanged += (_, _) => LayoutToolbar();
        return _toolbarBorder = new Border { Height = 38, Padding = new Thickness(8, 0, 8, 0), BorderThickness = new Thickness(0, 0, 0, 1), BorderBrush = Brush("SquillBorderSubtleBrush"), Background = Brush("SquillBgBaseBrush"), Child = row };
    }

    private StackPanel ButtonLabel(string text, string hint, bool chip)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        panel.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
        FrameworkElement hintElement = chip
            ? new ContentControl { Content = hint, Style = Res("KeyboardChipStyle"), VerticalAlignment = VerticalAlignment.Center }
            : new TextBlock { Text = hint, FontFamily = (Microsoft.UI.Xaml.Media.FontFamily)Application.Current.Resources["SquillFontMono"], FontSize = 11, Opacity = 0.7, VerticalAlignment = VerticalAlignment.Center };
        _chips.Add(hintElement);
        panel.Children.Add(hintElement);
        return panel;
    }

    private StackPanel TransactionLabel(string icon, string brush, string text, string hint)
    {
        var glyph = Track(Icons.Create(icon, 14, Brush(brush)), brush);
        glyph.VerticalAlignment = VerticalAlignment.Center;
        _txIcons.Add(glyph);
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center, Children = { glyph } };
        var label = new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center };
        _txLabels.Add(label);
        panel.Children.Add(label);
        var chip = new ContentControl { Content = hint, Style = Res("KeyboardChipStyle"), VerticalAlignment = VerticalAlignment.Center };
        _txChips.Add(chip);
        panel.Children.Add(chip);
        return panel;
    }

    private async void OnModeClicked(object sender, RoutedEventArgs e)
    {
        if (_tab is not { } tab)
            return;
        await tab.SetModeCommand.ExecuteAsync(ReferenceEquals(sender, _modeManual) ? TransactionMode.Manual : TransactionMode.AutoCommit);
        ShowTransaction();
    }

    private void ShowTransaction()
    {
        _toolbarSeparator.Background = ThemeBrush("SquillBorderBrush");
        if (_transaction is not { } tx)
            return;
        PaintMode(_modeAuto, tx.Mode == TransactionMode.AutoCommit);
        PaintMode(_modeManual, tx.Mode == TransactionMode.Manual);
        _modeAuto.IsEnabled = _modeManual.IsEnabled = tx.IsSupported;
        var tip = tx.IsSupported ? UiText.Get("tx.tooltip.mode") : UiText.Get("tx.unsupported");
        ToolTipService.SetToolTip(_modeAuto, tip);
        ToolTipService.SetToolTip(_modeManual, tip);
        var failed = tx.State == TransactionState.Failed;
        _pill.Visibility = tx.PendingCount > 0 || failed ? Visibility.Visible : Visibility.Collapsed;
        _pill.Background = ThemeBrush(failed ? "SquillDangerSoftBrush" : "SquillWarningSoftBrush");
        _pillText.Foreground = ThemeBrush(failed ? "SquillDangerBrush" : "SquillWarningBrush");
        var buttons = tx.Mode == TransactionMode.Manual || tx.State != TransactionState.None ? Visibility.Visible : Visibility.Collapsed;
        _txCommit.Visibility = _txRollback.Visibility = buttons;
        LayoutToolbar();
    }

    private void PaintMode(Button button, bool selected)
    {
        button.Background = ThemeBrush(selected ? "SquillAccentSoftBrush" : "SquillBgRaisedBrush");
        button.BorderBrush = ThemeBrush(selected ? "SquillAccentLineBrush" : "SquillBorderBrush");
        button.Foreground = ThemeBrush(selected ? "SquillAccentTextBrush" : "SquillFg2Brush");
    }

    // The pill and the transaction buttons make the left group wide: shrink the optional parts one level at a time until it fits next to the right group.
    private void LayoutToolbar()
    {
        if (_toolbarRow is null || _toolbarRow.ActualWidth <= 0)
            return;
        var tx = _transaction;
        var full = tx is null ? "" : tx.State == TransactionState.Failed ? UiText.Get("tx.status.failed") : UiText.FormatPlural("tx.pill", tx.PendingCount);
        var count = tx?.PendingCount.ToString(System.Globalization.CultureInfo.CurrentCulture) ?? "";
        for (var level = 0; level <= 5; level++)
        {
            foreach (var chip in _chips)
                chip.Visibility = level >= 1 ? Visibility.Collapsed : Visibility.Visible;
            foreach (var chip in _txChips)
                chip.Visibility = level >= 2 ? Visibility.Collapsed : Visibility.Visible;
            _pillText.Text = level >= 2 ? count : full;
            foreach (var icon in _txIcons)
                icon.Visibility = level is 3 or 4 ? Visibility.Collapsed : Visibility.Visible;
            foreach (var label in _txLabels)
                label.Visibility = level >= 5 ? Visibility.Collapsed : Visibility.Visible;
            _stop.Visibility = level >= 4 && _tab?.IsRunning != true ? Visibility.Collapsed : Visibility.Visible;
            _toolbarLeft.Measure(new Windows.Foundation.Size(double.PositiveInfinity, 38));
            _toolbarRight.Measure(new Windows.Foundation.Size(double.PositiveInfinity, 38));
            if (_toolbarLeft.DesiredSize.Width + _toolbarRight.DesiredSize.Width + 12 <= _toolbarRow.ActualWidth)
                break;
        }
    }

    private void OnTransactionChanged(object? sender, PropertyChangedEventArgs e) => ShowTransaction();

    private Border BuildSidePanel()
    {
        _sidePanel.Background = Brush("SquillBgSurfaceBrush");
        _sidePanel.BorderBrush = Brush("SquillBorderSubtleBrush");
        UnderlineTab(_historyTab, _historyTabBar, UiText.Get("editor.history"), () => SelectSideTab(history: true));
        UnderlineTab(_snippetsTab, _snippetsTabBar, UiText.Get("editor.snippets"), () => SelectSideTab(history: false));
        var tabs = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 0, 8, 0), Height = 36, Children = { _historyTabBar, _snippetsTabBar } };
        Grid.SetRow(_historyPanel, 1);
        Grid.SetRow(_snippetsPanel, 1);
        _sidePanel.Child = new Grid { RowDefinitions = { new RowDefinition { Height = GridLength.Auto }, new RowDefinition() }, Children = { tabs, _historyPanel, _snippetsPanel } };
        SelectSideTab(history: true);
        return _sidePanel;
    }

    private static void UnderlineTab(Button button, Border bar, string text, Action select)
    {
        button.Style = Res("GhostButtonStyle");
        button.Content = text;
        button.Height = 34;
        button.CornerRadius = new CornerRadius(0);
        button.Padding = new Thickness(10, 0, 10, 0);
        button.Click += (_, _) => select();
        bar.Child = button;
    }

    private void SelectSideTab(bool history)
    {
        _historyPanel.Visibility = history ? Visibility.Visible : Visibility.Collapsed;
        _snippetsPanel.Visibility = history ? Visibility.Collapsed : Visibility.Visible;
        _historyTabBar.BorderBrush = Brush(history ? "SquillAccentBrush" : "SquillBgSurfaceBrush");
        _snippetsTabBar.BorderBrush = Brush(history ? "SquillBgSurfaceBrush" : "SquillAccentBrush");
        _historyTab.Foreground = Brush(history ? "SquillFgBrush" : "SquillFg3Brush");
        _snippetsTab.Foreground = Brush(history ? "SquillFg3Brush" : "SquillFgBrush");
    }

    private void ToggleSidePanel()
    {
        _sidePanel.Visibility = _sidePanel.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        if (_sidePanel.Visibility != Visibility.Visible)
            return;
        _historyPanel.Reload();
        _snippetsPanel.Reload();
    }

    /// <summary>Gives the history and snippets of the right panel their view-models.</summary>
    /// <param name="history">The history view-model.</param>
    /// <param name="snippets">The snippets view-model.</param>
    public void AttachPanels(HistoryViewModel history, SnippetsViewModel snippets)
    {
        _historyPanel.Attach(history);
        _snippetsPanel.Attach(snippets);
    }

    /// <summary>Colors the 3 px stripe along the editor with the environment of the connection; hidden for <see cref="ConnectionEnvironment.None"/>.</summary>
    /// <param name="environment">The environment of the active connection.</param>
    public void SetEnvironment(ConnectionEnvironment environment)
    {
        var look = ChromeFormat.Environment(environment);
        _envStripe.Visibility = look is null ? Visibility.Collapsed : Visibility.Visible;
        if (look is { } value)
            _envStripe.Background = Brush($"SquillEnv{value.Suffix}Brush");
    }

    /// <summary>Gets or sets the service that reports grid paste errors.</summary>
    public IDialogService? Dialogs
    {
        get => _grid.Dialogs;
        set => _chartView.Dialogs = _grid.Dialogs = value;
    }

    /// <summary>Shows another tab, or nothing when <see langword="null"/>.</summary>
    /// <param name="tab">The tab to show.</param>
    public void Show(QueryTabViewModel? tab)
    {
        if (_tab is not null)
        {
            _tab.PropertyChanged -= OnTabPropertyChanged;
            _tab.Results.CollectionChanged -= OnResultsChanged;
            _tab.ResultsReplacing -= OnResultsReplacing;
            _tab.ResultsReplaced -= OnResultsReplaced;
        }

        // A control has a single parent: release the previous editor before another tab shows its own.
        _editorHost.Child = null;
        if (_clickEditor is not null)
            _clickEditor.DefinitionRequested -= OnDefinitionRequested;
        _clickEditor = tab?.Editor as LoomSqlEditor;
        if (_clickEditor is not null)
            _clickEditor.DefinitionRequested += OnDefinitionRequested;
        _tab = tab;
        if (_transaction is not null)
            _transaction.PropertyChanged -= OnTransactionChanged;
        _transaction = tab?.Transaction;
        if (_transaction is not null)
            _transaction.PropertyChanged += OnTransactionChanged;
        Visibility = tab is null ? Visibility.Collapsed : Visibility.Visible;
        if (tab is not null)
        {
            tab.PropertyChanged += OnTabPropertyChanged;
            tab.Results.CollectionChanged += OnResultsChanged;
            tab.ResultsReplacing += OnResultsReplacing;
            tab.ResultsReplaced += OnResultsReplaced;
            _editorHost.Child = (tab.Editor as IEditorControl)?.Control;
        }

        _parameters.Attach(tab);
        _conflict.Attach(tab);
        _run.Command = tab?.RunCommand;
        _script.Command = tab?.RunAllCommand;
        _script.Flyout = tab is null ? null : ScriptPolicyMenu.Build(tab);
        _ = tab?.LoadScriptPolicyAsync();
        _stop.Command = tab?.CancelCommand;
        _autoRefresh.Flyout = tab is null ? null : AutoRefreshMenu.Build(tab);
        _explain.Command = tab?.ExplainCommand;
        _analyze.Command = tab?.AnalyzeCommand;
        _txCommit.Command = tab?.CommitCommand;
        _txRollback.Command = tab?.RollbackCommand;
        _format.Command = tab?.FormatDocumentCommand;
        RebuildResultTabs();
        ShowResult();
        ShowRunning();
        ShowPlanButtons();
        ShowAutoRefresh();
        ShowTransaction();
    }

    // Keeps what the user arranged in the grid across a refresh: the view-model swaps the results between these two events.
    private void OnResultsReplacing()
    {
        _columnMenu.Hide();
        _viewMemo = _result?.Kind == ResultKind.Grid ? _grid.Canvas.SaveView() : null;
        _gridHadFocus = _grid.Canvas.SurfaceHasFocus;
    }

    private void OnResultsReplaced()
    {
        if (_viewMemo is { } memo && _result?.Kind == ResultKind.Grid && _grid.DataSource?.Columns.Count == memo.ColumnCount)
        {
            _grid.Canvas.RestoreView(memo);
            if (_gridHadFocus)
                _grid.Canvas.FocusSurface();
        }

        _viewMemo = null;
    }

    private void OnResultsChanged(object? sender, NotifyCollectionChangedEventArgs e) => RebuildResultTabs();

    private void RebuildResultTabs()
    {
        foreach (var result in _resultButtons.Keys)
            result.PropertyChanged -= OnResultPropertyChanged;
        _resultButtons.Clear();
        _resultTabs.Children.Clear();
        foreach (var result in _tab?.Results ?? [])
        {
            var count = new TextBlock { Style = Res("MonoTextBlockStyle"), FontSize = 12, Foreground = Brush("SquillFg3Brush"), VerticalAlignment = VerticalAlignment.Center };
            var title = new TextBlock { Text = result.Title, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            var button = new Button
            {
                Style = Res("GhostButtonStyle"),
                Height = 24,
                MinHeight = 24,
                Padding = new Thickness(10, 0, 10, 0),
                Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { title, count } },
            };
            button.Click += (_, _) => _tab!.SelectedResult = result;
            result.PropertyChanged += OnResultPropertyChanged;
            _resultButtons[result] = (button, count);
            _resultTabs.Children.Add(button);
            ShowCount(result);
        }
    }

    private void ShowCount(ResultViewModel result)
    {
        var (_, count) = _resultButtons[result];
        count.Text = result.CountText;
        count.Foreground = ThemeBrush("SquillFg3Brush");
        count.Visibility = result.CountText.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnResultPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ResultViewModel.CountText) && sender is ResultViewModel counted && _resultButtons.ContainsKey(counted))
        {
            ShowCount(counted);
            if (sender == _result)
                RefreshFooter();
        }
        else if (e.PropertyName == nameof(ResultViewModel.DisplayGrid) && sender == _result)
            ShowGrid();
        else if (e.PropertyName is nameof(ResultViewModel.Editor) or nameof(ResultViewModel.ReadOnlyReason) && sender == _result)
            ShowEditBar();
    }

    // The editor consumes Ctrl+Enter as a new line before the window accelerators run, so the run keys are taken on the way down.
    private LoomSqlEditor? _clickEditor;

    private void OnDefinitionRequested(object? sender, EventArgs e) => _tab?.GoToDefinitionCommand.Execute(null);

    private void OnEditorPreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (_tab is null || e.Key is not (VirtualKey.Enter or VirtualKey.F5 or VirtualKey.F12 or VirtualKey.F11 or VirtualKey.F7 or VirtualKey.F6 or VirtualKey.B or VirtualKey.Escape))
            return;
        var down = Windows.UI.Core.CoreVirtualKeyStates.Down;
        var ctrl = Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control).HasFlag(down);
        var shift = Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift).HasFlag(down);
        var alt = Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Menu).HasFlag(down);
        if (e.Key == VirtualKey.Escape)
        {
            _tab.ClearHighlightsCommand.Execute(null); // not handled: the editor still closes its own popups
            return;
        }

        if (e.Key == VirtualKey.F12 && !ctrl && !alt)
        {
            (shift ? _tab.FindUsagesCommand : _tab.GoToDefinitionCommand).Execute(null);
            e.Handled = true;
            return;
        }

        if (e.Key == VirtualKey.F11 && !ctrl && !alt)
        {
            (shift ? _tab.ShowBookmarksCommand : _tab.ToggleBookmarkCommand).Execute(null);
            e.Handled = true;
            return;
        }

        if (e.Key == VirtualKey.F7 && alt && !ctrl && !shift)
        {
            _tab.FindUsagesCommand.Execute(null);
            e.Handled = true;
            return;
        }

        if (e.Key == VirtualKey.B && ctrl && shift && !alt)
        {
            _tab.GoToDefinitionInDesignerCommand.Execute(null);
            e.Handled = true;
            return;
        }

        if (e.Key == VirtualKey.F6 && shift && !ctrl && !alt)
        {
            _tab.RenameCommand.Execute(null);
            e.Handled = true;
            return;
        }

        if (e.Key is VirtualKey.B or VirtualKey.F7 or VirtualKey.F12 or VirtualKey.F6)
            return;
        if (e.Key == VirtualKey.F5 || ctrl && !shift)
            _tab.RunCommand.Execute(null);
        else if (ctrl)
            _tab.RunAllCommand.Execute(null);
        else
            return;
        e.Handled = true;
    }

    private void OnTabPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(QueryTabViewModel.SelectedResult))
            ShowResult();
        else if (e.PropertyName == nameof(QueryTabViewModel.IsRunning))
        {
            ShowRunning();
            if (_tab?.IsRunning == true && !_tab.IsRefreshing)
                (_tab.Editor as LoomSqlEditor)?.HideSuggest();
        }
        else if (e.PropertyName is nameof(QueryTabViewModel.CanExplain) or nameof(QueryTabViewModel.CanAnalyze) or nameof(QueryTabViewModel.ExplainDisabledReason) or nameof(QueryTabViewModel.AnalyzeDisabledReason))
            ShowPlanButtons();
        else if (e.PropertyName is nameof(QueryTabViewModel.AutoRefreshInterval) or nameof(QueryTabViewModel.AutoRefreshLabel) or nameof(QueryTabViewModel.AutoRefreshToolTip) or nameof(QueryTabViewModel.AutoRefreshPausedReason) or nameof(QueryTabViewModel.CanRefresh))
            ShowAutoRefresh();
    }

    // The clock shows the interval next to the icon in the accent colour while auto-refresh is on.
    private void ShowAutoRefresh()
    {
        var tab = _tab;
        var label = tab?.AutoRefreshLabel ?? "";
        var brush = ThemeBrush(label.Length > 0 ? "SquillAccentTextBrush" : "SquillFg2Brush");
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        panel.Children.Add(Icons.Create("SquillIconTimer", 14, brush));
        if (label.Length > 0)
            panel.Children.Add(new TextBlock { Style = Res("MonoTextBlockStyle"), FontSize = 12, Foreground = brush, VerticalAlignment = VerticalAlignment.Center, Text = label });
        panel.Children.Add(Icons.Create("SquillIconCollapse", 10, ThemeBrush("SquillFg2Brush")));
        _autoRefresh.Content = panel;
        _autoRefresh.IsEnabled = tab is not null && (tab.CanRefresh || tab.AutoRefreshInterval is not null);
        ToolTipService.SetToolTip(_autoRefresh, tab?.AutoRefreshToolTip);
        AutomationProperties.SetName(_autoRefresh, (UiText.Get("query.autoRefresh.menu") + " " + label).TrimEnd());
        LayoutToolbar();
    }

    // The commands stay executable; the view-model says through CanExplain / CanAnalyze whether the statement qualifies and why not.
    private void ShowPlanButtons()
    {
        _explain.IsEnabled = _tab?.CanExplain == true;
        _analyze.IsEnabled = _tab?.CanAnalyze == true;
        ToolTipService.SetToolTip(_explain, _explain.IsEnabled ? null : _tab?.ExplainDisabledReason);
        ToolTipService.SetToolTip(_analyze, _analyze.IsEnabled ? null : _tab?.AnalyzeDisabledReason);
    }

    private void ShowRunning()
    {
        _progress.Visibility = _tab?.IsRunning == true ? Visibility.Visible : Visibility.Collapsed;
        _stop.IsEnabled = _tab?.IsRunning == true;
        LayoutToolbar();
    }

    private void ShowResult()
    {
        var result = _tab?.SelectedResult;
        if (_result is not null)
            _result.CopyRequested -= OnCopyRequested;
        if (!ReferenceEquals(_result, result))
            _chartOn = false;
        _result = result;
        if (result is not null)
            result.CopyRequested += OnCopyRequested;
        ShowActiveTab();
        _exportButton.IsEnabled = result?.Kind == ResultKind.Grid;
        ShowGrid();
        ShowEditBar();
        ShowChart();
        var isText = result?.Kind is ResultKind.Message or ResultKind.Messages;
        _message.Visibility = isText ? Visibility.Visible : Visibility.Collapsed;
        _message.Style = result?.Kind == ResultKind.Messages ? Res("MonoTextBlockStyle") : null;
        _message.Text = result?.Text ?? "";
        _report.Visibility = result?.Kind == ResultKind.Script ? Visibility.Visible : Visibility.Collapsed;
        _report.Show(result?.Kind == ResultKind.Script ? result.Report : null);
        _empty.Visibility = result is null ? Visibility.Visible : Visibility.Collapsed;
        RefreshFooter();
    }

    private void SetChartMode(bool chart)
    {
        _chartOn = chart;
        ShowChart();
    }

    // The chart replaces the grid in the same cell; its settings live with the grid data they were guessed from, in memory only.
    private void ShowChart()
    {
        var isGrid = _result?.Kind == ResultKind.Grid;
        var chart = isGrid && _chartOn && _result?.DisplayGrid is not null;
        _showGrid.IsChecked = !chart;
        _showChart.IsChecked = chart;
        _showGrid.Visibility = _showChart.Visibility = isGrid ? Visibility.Visible : Visibility.Collapsed;
        _grid.Visibility = isGrid && !chart ? Visibility.Visible : Visibility.Collapsed;
        _chartView.Visibility = chart ? Visibility.Visible : Visibility.Collapsed;
        if (_result?.DisplayGrid is { } source && chart)
            _chartView.Attach(_charts.GetValue(source, s => new ChartViewModel(s)), source.Columns.Select(c => c.Name).ToArray());
        else
            _chartView.Attach(null, Array.Empty<string>());
    }

    private void RefreshFooter()
    {
        var grid = _result?.Kind == ResultKind.Grid ? _result.DisplayGrid : null;
        _footer.Visibility = grid is null ? Visibility.Collapsed : Visibility.Visible;
        if (grid is null)
            return;
        _footerText.Text = _result?.View?.FooterText ?? EditBarFormat.Footer(grid.RowCount, grid.IsTruncated);
        _exportTitle.Text = UiText.Format("results.exportRows", EditBarFormat.Rows((_result?.Editor?.Grid ?? (IGridDataSource?)_result?.Grid)?.RowCount ?? grid.RowCount)); // export writes every loaded row, filtered or not
    }

    private void ShowFilterBar()
    {
        var state = _result?.Kind == ResultKind.Grid ? _result.View : null;
        if (!ReferenceEquals(state, _viewState))
        {
            if (_viewState is not null)
            {
                _viewState.PropertyChanged -= OnViewStateChanged;
                _viewState.Filters.CollectionChanged -= OnViewFiltersChanged;
            }

            _viewState = state;
            if (state is not null)
            {
                state.PropertyChanged += OnViewStateChanged;
                state.Filters.CollectionChanged += OnViewFiltersChanged;
            }
        }

        _filterBar.Attach(state);
        ShowHeaderMarks();
    }

    private void OnViewStateChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ResultViewState.FooterText))
            RefreshFooter();
        else if (e.PropertyName == nameof(ResultViewState.Sort))
            ShowHeaderMarks();
    }

    private void OnViewFiltersChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e) => ShowHeaderMarks();

    // The grid control only gets column numbers; it never sees the filter model.
    private void ShowHeaderMarks()
    {
        var canvas = _grid.Canvas;
        canvas.SortColumn = _viewState?.Sort?.Column ?? -1;
        canvas.SortDescending = _viewState?.Sort?.Descending ?? false;
        canvas.FilteredColumns = _viewState is null ? [] : [.. _viewState.Filters.Select(c => c.Filter.Column)];
        canvas.ForeignKeyColumns = _result?.DisplayGrid is { } grid ? [.. Enumerable.Range(0, grid.Columns.Count).Where(c => _result.ForeignKeysAt(c).Count > 0)] : [];
    }

    private void OnColumnMenuRequested(object? sender, ColumnMenuRequestedEventArgs e)
    {
        if (_viewState?.OpenColumnMenu(e.Column) is not { } menu)
            return;
        var hasFilter = _viewState.Filters.Any(c => c.Filter.Column == e.Column);
        _columnMenu.Show(_grid.Canvas, menu, hasFilter, e.Anchor, () => _ = ShowColumnMapAsync(e.Column));
    }

    // The column's loaded values drawn as shapes over the grid, until the user closes it or another result arrives.
    private async Task ShowColumnMapAsync(int column)
    {
        if (_result is not { DisplayGrid: { } grid } result || column < 0 || column >= grid.Columns.Count)
            return;
        _mapTitle.Text = grid.Columns[column].Name;
        await result.ShowGeometryCommand.ExecuteAsync(column);
        if (ReferenceEquals(result, _result))
        {
            _mapViewer.Attach(result.Geometry);
            _mapHost.Visibility = Visibility.Visible;
        }
    }

    private void CloseColumnMap()
    {
        _mapHost.Visibility = Visibility.Collapsed;
        _mapViewer.Attach(null);
    }

    private void OnCopyRequested(CopyAsRequest request)
    {
        var package = new Windows.ApplicationModel.DataTransfer.DataPackage();
        package.SetText(request.Text);
        Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(package);
        if (request.Notice is not null)
            _footerText.Text += "  -  " + request.Notice;
    }

    // Copy (TSV) and Copy as > formats; the SQL formats that key on a table are disabled with the reason in a tooltip.
    private void OnBodyMenuRequested(object? sender, ColumnMenuRequestedEventArgs e)
    {
        if (_result is not { } result)
            return;
        MenuFlyoutItem Item(string text, RowTextFormat format, bool remember)
        {
            var item = new MenuFlyoutItem { Text = text, IsEnabled = result.CanCopyAs(format) };
            item.Click += (_, _) =>
            {
                if (remember)
                    _lastCopyFormat = format;
                result.CopyAsCommand.Execute(format);
            };
            if (!item.IsEnabled)
                ToolTipService.SetToolTip(item, UiText.Get("results.copyAs.noKey"));
            return item;
        }

        var copyAs = new MenuFlyoutSubItem { Text = UiText.Get("results.copyAs") };
        foreach (var (format, key) in CopyFormats)
            copyAs.Items.Add(Item(UiText.Get(key), format, true));
        var menu = new MenuFlyout();
        menu.Items.Add(Item(UiText.Get("results.copy"), RowTextFormat.Tsv, false));
        menu.Items.Add(copyAs);
        AddKeyItems(menu, result, (int)_grid.Canvas.PressedRow, _grid.Canvas.PressedColumn, false);
        menu.ShowAt(_grid.Canvas, new FlyoutShowOptions { Position = e.Anchor });
    }

    // Ctrl+B: follow the foreign key of the active cell; a menu when the column belongs to several keys.
    private void OnForeignKeyKey()
    {
        if (_result is not { } result || !_grid.Canvas.Selection.HasSelection)
            return;
        var row = (int)_grid.Canvas.Selection.ActiveRow;
        var column = _grid.Canvas.Selection.ActiveColumn;
        var keys = result.ForeignKeysAt(column);
        if (keys.Count == 1)
        {
            var jump = new KeyJump(row, keys[0]);
            if (result.CanFollow(jump))
                result.OpenReferencedRowCommand.Execute(jump);
        }
        else if (keys.Count > 1)
        {
            var menu = new MenuFlyout();
            AddKeyItems(menu, result, row, column, true);
            menu.ShowAt(_grid.Canvas, new FlyoutShowOptions { Position = new Windows.Foundation.Point(48, 48) });
        }
    }

    // Go to referenced row (a submenu when several keys include the column) and Referencing rows >; code-built, no ItemsSource.
    private static void AddKeyItems(MenuFlyout menu, ResultViewModel result, int row, int column, bool referencedOnly)
    {
        var keys = result.ForeignKeysAt(column);
        var referencing = referencedOnly ? [] : result.ReferencingTables(row);
        if ((keys.Count > 0 && !referencedOnly) || referencing.Count > 0)
            menu.Items.Add(new MenuFlyoutSeparator());
        MenuFlyoutItem Item(string text, KeyJump jump, IRelayCommand command)
        {
            var item = new MenuFlyoutItem { Text = text, IsEnabled = result.CanFollow(jump) };
            item.Click += (_, _) => command.Execute(jump);
            return item;
        }

        if (keys.Count == 1)
        {
            menu.Items.Add(Item(UiText.Get("results.fk.goTo"), new KeyJump(row, keys[0]), result.OpenReferencedRowCommand));
        }
        else if (keys.Count > 1)
        {
            var sub = new MenuFlyoutSubItem { Text = UiText.Get("results.fk.goTo") };
            foreach (var key in keys)
                sub.Items.Add(Item($"{key.ReferencedTable} ({string.Join(", ", key.Columns)})", new KeyJump(row, key), result.OpenReferencedRowCommand));
            menu.Items.Add(sub);
        }

        if (referencing.Count > 0)
        {
            var sub = new MenuFlyoutSubItem { Text = UiText.Get("results.fk.referencing") };
            foreach (var r in referencing)
                sub.Items.Add(Item($"{r.Child.Name} ({string.Join(", ", r.Key.Columns)})", new KeyJump(row, r.Key, r.Child), result.OpenReferencingRowsCommand));
            menu.Items.Add(sub);
        }
    }

    private static readonly (RowTextFormat Format, string Key)[] CopyFormats =
    [
        (RowTextFormat.Csv, "results.copyAs.csv"), (RowTextFormat.Json, "results.copyAs.json"), (RowTextFormat.Markdown, "results.copyAs.markdown"),
        (RowTextFormat.Insert, "results.copyAs.insert"), (RowTextFormat.Update, "results.copyAs.update"), (RowTextFormat.Delete, "results.copyAs.delete"),
        (RowTextFormat.SqlInList, "results.copyAs.inList"),
    ];

    private void ShowEditBar()
    {
        if (_editor is not null)
        {
            _editor.PropertyChanged -= OnEditorChanged;
            _editor.Issues.CollectionChanged -= OnEditorChanged;
        }

        _editor = _result?.Editor;
        _rowTools.Visibility = _editor is null ? Visibility.Collapsed : Visibility.Visible;
        var filtered = _editor?.Grid.IsViewActive == true; // a filter, search or sort makes the grid read-only (ADR 0014)
        _markerLook = EditBarFormat.Marker(filtered ? null : _editor?.Target.KeyColumns, _editor is null || filtered ? _result?.ReadOnlyReason : null);
        ShowMarker();
        _previewSql.Command = _editor?.PreviewScriptCommand;
        _commit.Command = _editor?.CommitCommand;
        _discard.Command = _editor?.DiscardCommand;
        RefreshEditBar();
        if (_editor is null)
            return;
        _editor.PropertyChanged += OnEditorChanged;
        _editor.Issues.CollectionChanged += OnEditorChanged;
    }

    private void OnEditorChanged(object? sender, EventArgs e) => RefreshEditBar();

    private void RefreshEditBar()
    {
        _editBar.Visibility = _editor?.HasPendingChanges == true ? Visibility.Visible : Visibility.Collapsed;
        if (_editor is null)
            return;
        _editStatus.Text = EditBarFormat.Pending(_editor.PendingCount);
        var edits = ChangeSetBuilder.Build(_editor.Grid, _editor.Target).Edits;
        _editDetail.Text = EditBarFormat.Changes(edits.Count(e => e.Edit is UpdateRow), edits.Count(e => e.Edit is InsertRow), edits.Count(e => e.Edit is DeleteRow));
        _issuesButton.Visibility = _editor.Issues.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        _issuesButton.Content = $"⚠ {_editor.Issues.Count}";
        _issueList.ItemsSource = _editor.Issues.Select(i => new IssueItem(i, EditBarFormat.Describe(i))).ToList();
    }

    private void OnIssueClicked(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is not IssueItem { Issue: var issue } || _editor is null || _result?.Selection is not { } selection)
            return;
        var column = EditBarFormat.ColumnIndex(issue, _editor.Grid.Columns.Select(c => c.Name).ToArray());
        selection.SelectCell(issue.Row, column, false);
        _grid.Canvas.Redraw();
        _issuesButton.Flyout?.Hide();
    }

    private void ShowGrid()
    {
        var result = _result;
        // Selection and controller first: assigning the data source clears the selection.
        _grid.Selection = result?.Selection ?? new GridSelection();
        _grid.EditController = result?.EditController;
        _grid.DataSource = result?.DisplayGrid;
        _preview.Attach(result?.Preview);
        CloseColumnMap();
        ShowFilterBar();
    }

    private sealed record IssueItem(EditIssue Issue, string Text)
    {
        public override string ToString() => Text;
    }

    private static Style Res(string key) => (Style)Application.Current.Resources[key];

    private void OnBusyChanged(object? sender, bool busy)
    {
        if (busy)
        {
            _busy.Show();
        }
        else
        {
            _busy.Hide();
        }
    }

    private static Microsoft.UI.Xaml.Media.Brush Brush(string key) => Tokens.Brush(key);
}
