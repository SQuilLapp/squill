using System.ComponentModel;
using System.Globalization;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Controls.Shapes;
using Avalonia.Controls.Primitives;
using Avalonia.Automation;
using Avalonia.Layout;
using Squill.Presentation.Localization;
using CommunityToolkit.Mvvm.Input;
using Squill.Core;
using Squill.Core.Editing;
using Squill.Core.Transactions;
using Squill.Presentation.Sessions;
using Squill.Presentation.Editing;
using Squill.Presentation.Results;
using Squill.Presentation.Results.Charts;
using Squill.App.Avalonia.Controls;
using Squill.App.Avalonia.Editors;
using Squill.App.Avalonia.Services;
using Squill.Presentation.Keymap;
using Squill.Presentation.Panels;
using Squill.Presentation.Query;

namespace Squill.App.Avalonia.Views;

/// <summary>The editor of a query tab above its result.</summary>
public sealed partial class QueryTabView : UserControl
{
    private QueryTabViewModel? _tab;
    private readonly AssistantPanel _assistant = new();
    private readonly GridSplitter _assistantSplitter = new() { Width = 5, ResizeDirection = GridResizeDirection.Columns, ResizeBehavior = GridResizeBehavior.PreviousAndNext, IsVisible = false };
    private Squill.Presentation.Assistant.AssistantViewModel? _assistantVm;
    private ResultViewModel? _result;
    private RowTextFormat _lastCopyFormat = RowTextFormat.Csv;
    private ResultEditorViewModel? _editor;
    private SessionTransaction? _transaction;
    private ResultViewState? _viewState;
    private readonly ColumnMenu _columnMenu = new();
    private GridViewMemo? _viewMemo;
    private bool _gridHadFocus;
    private bool _chartOn;
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<IGridDataSource, ChartViewModel> _charts = [];

    /// <summary>Creates the view.</summary>
    public QueryTabView()
    {
        InitializeComponent();
        _assistantSplitter.Bind(TemplatedControl.BackgroundProperty, this.GetResourceObservable("SquillBorderBrush"));
        Grid.SetColumn(_assistantSplitter, 1);
        Grid.SetColumn(_assistant, 2);
        Dock.Children.Add(_assistantSplitter);
        Dock.Children.Add(_assistant);
        _assistantSplitter.DragCompleted += (_, _) =>
        {
            if (_assistantVm?.Panel is { } state)
                state.Width = Dock.ColumnDefinitions[2].ActualWidth;
            SyncAssistantDock();
        };
        Dock.SizeChanged += (_, _) => SyncAssistantDock();
        GridToggle.Click += (_, _) => SetChartMode(false);
        ChartToggle.Click += (_, _) => SetChartMode(true);
        MapClose.Content = UiText.Get("preview.close");
        MapClose.Click += (_, _) => CloseColumnMap();
        Preview.OpenChanged += (_, open) => SyncPreviewColumn(open);
        ResultGrid.BusyChanged += OnBusyChanged;
        Preview.BusyChanged += OnBusyChanged;
        SyncPreviewColumn(false);
        Empty.Text = UiText.Get("results.empty");
        IsVisible = false;
        Toolbar.SizeChanged += (_, _) => LayoutToolbar();
        ResultGrid.Dialogs = Chart.Dialogs = new AvaloniaDialogService();
        ResultGrid.Canvas.ColumnMenuRequested += OnColumnMenuRequested;
        ResultGrid.Canvas.BodyMenuRequested += OnBodyMenuRequested;
        ResultGrid.Canvas.ForeignKeyRequested += (_, _) => OnForeignKeyKey();
        ResultGrid.Canvas.FollowCellRequested += (_, e) => FollowAt(e.Row, e.Column, e.Anchor);
        ResultGrid.Canvas.CopyAgainRequested += (_, _) => _result?.CopyAsCommand.Execute(_lastCopyFormat);
        ResultGrid.Canvas.ColumnSortRequested += (_, e) => _viewState?.ToggleSort(e.Column);
        EditorHost.AddHandler(KeyDownEvent, OnEditorPreviewKeyDown, RoutingStrategies.Tunnel);
        var keys = new KeyBindingSet(ResultsPanel);
        keys.Add("script.save", () => _result?.Editor?.CommitCommand.Execute(null));
        keys.Add("grid.find", ResultSearch.FocusSearch, () => !Preview.IsEditorFocused);
        new KeyBindingSet(ParametersPanel).AddCommand("query.run", () => _tab?.RunParametersCommand);
        KeymapInput.Follow(this, ShowShortcuts);
        BuildHeader();
    }

    private void ShowShortcuts()
    {
        ResultSearch.RefreshHints();
        SetEditTips();
        InvalidateHeader();
        ToolTip.SetTip(AssistantButton, UiText.Format("assistant.toggleTip", KeymapInput.Display("assistant.toggle")));
        KeymapInput.Show(RunChip, "query.run");
        KeymapInput.Show(ScriptChipText, "query.runAll");
        KeymapInput.Show(AnalyzeChipText, "query.analyze");
        KeymapInput.Show(TxCommitChipText, "query.commit");
        KeymapInput.Show(TxRollbackChipText, "query.rollback");
    }

    private AvaloniaSqlEditor? _clickEditor;
    private readonly MenuItem _moreCsv = new() { Header = UiText.Get("results.export") + " CSV" };
    private readonly MenuItem _moreJson = new() { Header = UiText.Get("results.export") + " JSON" };
    private readonly MenuItem _moreDelete = new() { Header = UiText.Get("results.header.delete") };
    private readonly MenuItem _moreRevert = new() { Header = UiText.Get("results.header.revert") };
    private ResultHeaderWidths? _headerWidths;
    private GridSelection? _selection;
    private bool _editable;
    private bool _editShown;

    private void OnDefinitionRequested(object? sender, EventArgs e) => _tab?.GoToDefinitionCommand.Execute(null);

    // Taken on the way down: the editor has its own bindings for some of these keys. Esc is not marked handled, the window still cancels the run and the editor closes its popups.
    private void OnEditorPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (_tab is not { } tab)
            return;
        if (e.Key == Key.Escape)
        {
            tab.ClearHighlightsCommand.Execute(null);
            return;
        }

        bool Is(string actionId) => KeymapInput.Matches(actionId, e, KeymapScope.Editor);
        var command =
            Is("query.goToDefinition") ? tab.GoToDefinitionCommand
            : Is("query.findUsages") || Is("query.findUsagesAlt") ? tab.FindUsagesCommand
            : Is("query.rename") ? tab.RenameCommand
            : Is("query.toggleBookmark") ? tab.ToggleBookmarkCommand
            : Is("query.bookmarks") ? tab.ShowBookmarksCommand
            : Is("query.goToDefinitionInDesigner") ? tab.GoToDefinitionInDesignerCommand
            : (System.Windows.Input.ICommand?)null;
        if (command is null)
            return;
        command.Execute(null);
        e.Handled = true;
    }

    /// <summary>Gets the content of the open column menu, or <see langword="null"/> when none is open (for tests).</summary>
    internal Control? ColumnMenuContent => _columnMenu.Content;

    /// <summary>Gets or sets the font size of the editor in points.</summary>
    public double EditorFontSize
    {
        get => TextElement.GetFontSize(EditorHost);
        set => TextElement.SetFontSize(EditorHost, value);
    }

    /// <summary>Gives the history and snippets of the right panel their view-models.</summary>
    /// <param name="history">The history view-model.</param>
    /// <param name="snippets">The snippets view-model.</param>
    public void AttachPanels(HistoryViewModel history, SnippetsViewModel snippets)
    {
        HistoryPanel.DataContext = history;
        SnippetsPanel.DataContext = snippets;
    }

    private void OnHistoryClicked(object? sender, RoutedEventArgs e)
    {
        SidePanel.IsVisible = !SidePanel.IsVisible;
        if (!SidePanel.IsVisible)
            return;
        (HistoryPanel.DataContext as HistoryViewModel)?.LoadCommand.Execute(null);
        (SnippetsPanel.DataContext as SnippetsViewModel)?.LoadCommand.Execute(null);
    }

    /// <summary>Colors the 3 px stripe along the editor with the environment of the connection; hidden for <see cref="ConnectionEnvironment.None"/>.</summary>
    /// <param name="environment">The environment of the active connection.</param>
    public void SetEnvironment(ConnectionEnvironment environment)
    {
        var key = environment switch
        {
            ConnectionEnvironment.Production => "SquillEnvProdBrush",
            ConnectionEnvironment.Staging => "SquillEnvStagingBrush",
            ConnectionEnvironment.Development => "SquillEnvDevBrush",
            ConnectionEnvironment.Local => "SquillEnvLocalBrush",
            _ => null,
        };
        EnvStripe.IsVisible = key is not null;
        if (key is not null)
            EnvStripe.Bind(Border.BackgroundProperty, EnvStripe.GetResourceObservable(key));
    }

    private void OnAssistantChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Squill.Presentation.Assistant.AssistantViewModel.IsOpen))
            SyncAssistantDock();
        if (e.PropertyName == nameof(Squill.Presentation.Assistant.AssistantViewModel.IsReady))
            ShowFixWithAi();
    }

    // The entry point is there whenever the tab has an assistant, also while the feature is off; the panel column and its splitter collapse to 0 while closed.
    private void SyncAssistantDock()
    {
        var open = _assistantVm?.IsOpen == true;
        AssistantButton.IsVisible = _assistantVm is not null;
        if (open)
            AssistantButton.Bind(TemplatedControl.BackgroundProperty, this.GetResourceObservable("SquillBgActiveBrush"));
        else
            AssistantButton.ClearValue(TemplatedControl.BackgroundProperty);
        var columns = Dock.ColumnDefinitions;
        // The editor keeps at least 300 px: a wide panel in a narrow window gives way.
        var room = Math.Max(Squill.Presentation.Assistant.AssistantPanelState.MinWidth, Dock.Bounds.Width - 300);
        columns[0].Width = new GridLength(1, GridUnitType.Star);
        columns[1].Width = new GridLength(open ? 5 : 0);
        columns[2].MinWidth = open ? Squill.Presentation.Assistant.AssistantPanelState.MinWidth : 0;
        columns[2].MaxWidth = open ? Math.Min(Squill.Presentation.Assistant.AssistantPanelState.MaxWidth, room) : 0;
        columns[2].Width = new GridLength(open ? _assistantVm?.Panel?.Width ?? 380 : 0);
        _assistantSplitter.IsVisible = open;
    }

    private void ShowFixWithAi() => FixWithAiButton.IsVisible = _result?.IsFailure == true && _assistantVm?.IsReady == true;

    private void OnFixWithAiClicked(object? sender, RoutedEventArgs e) => _ = _assistantVm?.BeginAsync(Squill.Presentation.Assistant.AssistantAction.Fix);

    private void OnAssistantClicked(object? sender, RoutedEventArgs e)
    {
        if (_assistantVm is null)
            return;
        if (_assistantVm.IsOpen)
            _assistantVm.IsOpen = false;
        else
            _ = _assistantVm.BeginAsync(Squill.Presentation.Assistant.AssistantAction.Generate);
    }

    /// <inheritdoc />
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_tab is not null)
        {
            _tab.PropertyChanged -= OnTabPropertyChanged;
            _tab.ResultsReplacing -= OnResultsReplacing;
            _tab.ResultsReplaced -= OnResultsReplaced;
        }

        // A control has a single parent: release the previous editor before another tab shows its own.
        EditorHost.Child = null;
        if (_clickEditor is not null)
            _clickEditor.DefinitionRequested -= OnDefinitionRequested;
        if (_assistantVm is not null)
            _assistantVm.PropertyChanged -= OnAssistantChanged;
        _tab = DataContext as QueryTabViewModel;
        _assistantVm = _tab?.Assistant;
        if (_assistantVm is not null)
            _assistantVm.PropertyChanged += OnAssistantChanged;
        _assistant.Attach(_assistantVm);
        SyncAssistantDock();
        ShowFixWithAi();
        _clickEditor = _tab?.Editor as AvaloniaSqlEditor;
        if (_clickEditor is not null)
            _clickEditor.DefinitionRequested += OnDefinitionRequested;
        IsVisible = _tab is not null;
        if (_tab is not null)
        {
            _tab.PropertyChanged += OnTabPropertyChanged;
            _tab.ResultsReplacing += OnResultsReplacing;
            _tab.ResultsReplaced += OnResultsReplaced;
            EditorHost.Child = (_tab.Editor as AvaloniaSqlEditor)?.Control;
        }
        if (_transaction is not null)
            _transaction.PropertyChanged -= OnTransactionChanged;
        _transaction = _tab?.Transaction;
        if (_transaction is not null)
            _transaction.PropertyChanged += OnTransactionChanged;
        ShowResult();
        ShowPlanButtons();
        ShowAutoRefresh();
        ShowTransaction();
        ScriptButton.Flyout = _tab is null ? null : ScriptPolicyMenu.Build(_tab);
        _ = _tab?.LoadScriptPolicyAsync();
    }

    // Keeps what the user arranged in the grid across a refresh: the view-model swaps the results between these two events.
    private void OnResultsReplacing()
    {
        _columnMenu.Hide();
        _viewMemo = _result?.Kind == ResultKind.Grid ? ResultGrid.Canvas.SaveView() : null;
        _gridHadFocus = ResultGrid.Canvas.IsFocused;
    }

    private void OnResultsReplaced()
    {
        if (_viewMemo is { } memo && _result?.Kind == ResultKind.Grid && ResultGrid.DataSource?.Columns.Count == memo.ColumnCount)
        {
            ResultGrid.Canvas.RestoreView(memo);
            if (_gridHadFocus)
                ResultGrid.Canvas.Focus();
        }

        _viewMemo = null;
    }

    private void OnAutoRefreshClicked(object? sender, RoutedEventArgs e)
    {
        if (_tab is { } tab)
            AutoRefreshMenu.Build(tab).ShowAt(AutoRefreshButton);
    }

    // The clock shows the interval next to the icon in the accent colour while auto-refresh is on.
    private void ShowAutoRefresh()
    {
        var tab = _tab;
        var label = tab?.AutoRefreshLabel ?? "";
        AutoRefreshLabel.Text = label;
        AutoRefreshLabel.IsVisible = label.Length > 0;
        var brush = this.GetResourceObservable(label.Length > 0 ? "SquillAccentTextBrush" : "SquillFg2Brush");
        AutoRefreshIcon.Bind(Shape.StrokeProperty, brush);
        AutoRefreshLabel.Bind(TextBlock.ForegroundProperty, brush);
        AutoRefreshButton.IsEnabled = tab is not null && (tab.CanRefresh || tab.AutoRefreshInterval is not null);
        ToolTip.SetTip(AutoRefreshButton, tab?.AutoRefreshToolTip);
        global::Avalonia.Automation.AutomationProperties.SetName(AutoRefreshButton, (UiText.Get("query.autoRefresh.menu") + " " + label).TrimEnd());
        LayoutToolbar();
    }

    private void OnTransactionChanged(object? sender, PropertyChangedEventArgs e) => ShowTransaction();

    private async void OnModeClicked(object? sender, RoutedEventArgs e)
    {
        if (_tab is not { } tab)
            return;
        await tab.SetModeCommand.ExecuteAsync(ReferenceEquals(sender, TxManualButton) ? TransactionMode.Manual : TransactionMode.AutoCommit);
        ShowTransaction();
    }

    // The toggle and the buttons mirror the session transaction shared by every tab of the connection.
    private void ShowTransaction()
    {
        if (_transaction is not { } tx)
            return;
        TxAutoButton.IsChecked = tx.Mode == TransactionMode.AutoCommit;
        TxManualButton.IsChecked = tx.Mode == TransactionMode.Manual;
        TxMode.IsEnabled = tx.IsSupported;
        ToolTip.SetShowOnDisabled(TxMode, true);
        ToolTip.SetTip(TxMode, UiText.Get(tx.IsSupported ? "tx.tooltip.mode" : "tx.unsupported"));
        var failed = tx.State == TransactionState.Failed;
        TxPill.IsVisible = tx.PendingCount > 0 || failed;
        TxPill.Classes.Set("warning", !failed);
        TxPill.Classes.Set("danger", failed);
        TxRollbackButton.IsVisible = TxCommitButton.IsVisible = tx.Mode == TransactionMode.Manual || tx.State != TransactionState.None;
        LayoutToolbar();
    }

    // The pill and the transaction buttons widen the left group: shrink the optional parts one level at a time until it fits.
    private void LayoutToolbar()
    {
        var tx = _transaction;
        var available = Toolbar.Bounds.Width - Toolbar.Padding.Left - Toolbar.Padding.Right;
        if (tx is null || available <= 0)
            return;
        var full = tx.State == TransactionState.Failed ? UiText.Get("tx.status.failed") : UiText.FormatPlural("tx.pill", tx.PendingCount);
        var count = tx.PendingCount.ToString(CultureInfo.CurrentCulture);
        var right = FormatButton.Bounds.Width + HistoryButton.Bounds.Width + 12;
        for (var level = 0; level <= 4; level++)
        {
            TxCommitChip.IsVisible = TxRollbackChip.IsVisible = level < 1;
            TxPillText.Text = level >= 2 ? count : full;
            TxCommitIcon.IsVisible = TxRollbackIcon.IsVisible = level < 3;
            RunChip.IsVisible = ScriptChip.IsVisible = AnalyzeChip.IsVisible = level < 4;
            ToolbarLeft.Measure(Size.Infinity);
            if (ToolbarLeft.DesiredSize.Width <= available - right)
                break;
        }
    }

    private void OnTabPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(QueryTabViewModel.SelectedResult))
            ShowResult();
        else if (e.PropertyName == nameof(QueryTabViewModel.IsParametersPanelOpen) && _tab?.IsParametersPanelOpen == true)
            Dispatcher.UIThread.Post(FocusFirstEmptyParameter, DispatcherPriority.Loaded);
        else if (e.PropertyName == nameof(QueryTabViewModel.IsRunning) && _tab?.IsRunning == true && !_tab.IsRefreshing)
            (_tab.Editor as AvaloniaSqlEditor)?.HideSuggest();
        else if (e.PropertyName is nameof(QueryTabViewModel.CanExplain) or nameof(QueryTabViewModel.CanAnalyze) or nameof(QueryTabViewModel.ExplainDisabledReason) or nameof(QueryTabViewModel.AnalyzeDisabledReason))
            ShowPlanButtons();
        else if (e.PropertyName is nameof(QueryTabViewModel.AutoRefreshInterval) or nameof(QueryTabViewModel.AutoRefreshLabel) or nameof(QueryTabViewModel.AutoRefreshToolTip) or nameof(QueryTabViewModel.AutoRefreshPausedReason) or nameof(QueryTabViewModel.CanRefresh))
            ShowAutoRefresh();
    }

    private void FocusFirstEmptyParameter()
    {
        var boxes = ParameterRows.GetVisualDescendants().OfType<TextBox>().Where(b => b.IsEffectivelyEnabled).ToList();
        (boxes.FirstOrDefault(b => string.IsNullOrEmpty(b.Text)) ?? boxes.FirstOrDefault())?.Focus();
    }

    // The commands stay executable; the view-model says through CanExplain / CanAnalyze whether the statement qualifies and why not.
    private void ShowPlanButtons()
    {
        ExplainButton.IsEnabled = _tab?.CanExplain == true;
        AnalyzeButton.IsEnabled = _tab?.CanAnalyze == true;
        ToolTip.SetTip(ExplainButton, ExplainButton.IsEnabled ? null : _tab?.ExplainDisabledReason);
        ToolTip.SetTip(AnalyzeButton, AnalyzeButton.IsEnabled ? null : _tab?.AnalyzeDisabledReason);
    }

    private void ShowResult()
    {
        var result = _tab?.SelectedResult;
        if (_result is not null)
        {
            _result.PropertyChanged -= OnResultPropertyChanged;
            _result.CopyRequested -= OnCopyRequested;
        }

        if (!ReferenceEquals(_result, result))
            _chartOn = false;
        _result = result;
        if (_selection is not null)
            _selection.Changed -= OnSelectionChanged;
        _selection = result?.Selection;
        if (_selection is not null)
            _selection.Changed += OnSelectionChanged;
        CloseColumnMap();
        if (result is not null)
        {
            result.PropertyChanged += OnResultPropertyChanged;
            result.CopyRequested += OnCopyRequested;
        }

        ShowGrid();
        ShowFilterBar();
        ShowEditBar();
        ShowChartMode();
        Message.IsVisible = MessageHost.IsVisible = result?.Kind is ResultKind.Message or ResultKind.Messages;
        ShowFixWithAi();
        Message.Classes.Set("mono", result?.Kind == ResultKind.Messages);
        Message.Text = result?.Text;
        Report.IsVisible = result?.Kind == ResultKind.Script;
        Report.Show(result?.Kind == ResultKind.Script ? result.Report : null);
        Empty.IsVisible = result is null;
        ExportButton.IsEnabled = ViewMore.IsEnabled = result?.Kind == ResultKind.Grid;
        RefreshFooter();
        InvalidateHeader();
    }

    private void SetChartMode(bool chart)
    {
        _chartOn = chart;
        ShowChartMode();
    }

    // The chart replaces the grid in the same cell; its settings live with the grid data they were guessed from, in memory only.
    private void ShowChartMode()
    {
        var isGrid = _result?.Kind == ResultKind.Grid;
        var chart = isGrid && _chartOn && _result?.DisplayGrid is not null;
        GridToggle.IsChecked = !chart;
        ChartToggle.IsChecked = chart;
        ViewToggle.IsVisible = isGrid;
        InvalidateHeader();
        ResultGrid.IsVisible = isGrid && !chart;
        Chart.IsVisible = chart;
        if (_result?.DisplayGrid is { } source && chart)
            Chart.Attach(_charts.GetValue(source, s => new ChartViewModel(s)), source.Columns.Select(c => c.Name).ToArray());
        else
            Chart.Attach(null, Array.Empty<string>());
    }

    private void OnResultPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ResultViewModel.DisplayGrid))
        {
            ShowGrid();
            ShowChartMode();
        }
        else if (e.PropertyName == nameof(ResultViewModel.HasSource))
            ShowHeaderMarks();
        else if (e.PropertyName is nameof(ResultViewModel.Editor) or nameof(ResultViewModel.ReadOnlyReason))
            ShowEditBar();
        else if (e.PropertyName == nameof(ResultViewModel.CountText))
        {
            RefreshFooter();
            InvalidateHeader();
        }
    }

    private void RefreshFooter()
    {
        var grid = _result?.Kind == ResultKind.Grid ? _result.DisplayGrid : null;
        Footer.IsVisible = grid is not null;
        if (grid is null)
            return;
        var loaded = DisplayFormat.Count(grid.RowCount);
        FooterText.Text = _result?.View?.FooterText ?? UiText.Format("results.footer", loaded, grid.IsTruncated ? loaded + "+" : loaded);
        ExportTitle.Text = UiText.Format("results.exportRows", DisplayFormat.Count((_result?.Editor?.Grid ?? (IGridDataSource?)_result?.Grid)?.RowCount ?? grid.RowCount)); // export writes every loaded row, filtered or not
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

        FilterBar.Attach(state);
        ResultSearch.Attach(state);
        ShowHeaderMarks();
    }

    private void OnViewStateChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ResultViewState.FooterText))
            RefreshFooter();
        else if (e.PropertyName == nameof(ResultViewState.IsActive))
            ShowEditBar();
        else if (e.PropertyName == nameof(ResultViewState.Sort))
            ShowHeaderMarks();
    }

    private void OnViewFiltersChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e) => ShowHeaderMarks();

    // The grid control only gets column numbers; it never sees the filter model.
    private void ShowHeaderMarks()
    {
        var canvas = ResultGrid.Canvas;
        canvas.SortColumn = _viewState?.Sort?.Column ?? -1;
        canvas.SortDescending = _viewState?.Sort?.Descending ?? false;
        canvas.FilteredColumns = _viewState is null ? new HashSet<int>() : _viewState.Filters.Select(c => c.Filter.Column).ToHashSet();
        canvas.ForeignKeyColumns = _result?.DisplayGrid is { } grid ? Enumerable.Range(0, grid.Columns.Count).Where(c => _result.ForeignKeysAt(c).Count > 0).ToHashSet() : new HashSet<int>();
        var result = _result?.DisplayGrid is null ? null : _result;
        canvas.FollowColumns = result is null ? new HashSet<int>() : result.NavigableColumns.ToHashSet();
        canvas.CanFollowCell = result is null ? null : result.CanFollowAt;
        canvas.FollowTip = result is null ? null : (r, c) => result.FollowTipAt(r, c, KeymapInput.Display("grid.followForeignKey"));
    }

    private void OnColumnMenuRequested(object? sender, ColumnMenuRequestedEventArgs e)
    {
        if (_viewState?.OpenColumnMenu(e.Column) is not { } menu)
            return;
        var hasFilter = _viewState.Filters.Any(c => c.Filter.Column == e.Column);
        _columnMenu.Show(ResultGrid, menu, hasFilter, e.Anchor, () => _ = ShowColumnMapAsync(e.Column));
    }

    // The column's loaded values drawn as shapes over the grid, until the user closes it or another result arrives.
    private async Task ShowColumnMapAsync(int column)
    {
        if (_result is not { DisplayGrid: { } grid } result || column < 0 || column >= grid.Columns.Count)
            return;
        MapTitle.Text = grid.Columns[column].Name;
        await result.ShowGeometryCommand.ExecuteAsync(column);
        if (ReferenceEquals(result, _result))
        {
            MapViewer.Attach(result.Geometry);
            MapHost.IsVisible = true;
        }
    }

    private void CloseColumnMap()
    {
        MapHost.IsVisible = false;
        MapViewer.Attach(null);
    }

    private async void OnCopyRequested(CopyAsRequest request)
    {
        if (TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
            await clipboard.SetTextAsync(request.Text);
        if (request.Notice is not null)
            FooterText.Text += "  -  " + request.Notice;
    }

    // Copy (TSV) and Copy as > formats; the SQL formats that key on a table are disabled with the reason in a tooltip.
    private void OnBodyMenuRequested(object? sender, ColumnMenuRequestedEventArgs e)
    {
        if (_result is not { } result)
            return;
        MenuItem Item(string text, RowTextFormat format, bool remember)
        {
            var item = new MenuItem { Header = text, IsEnabled = result.CanCopyAs(format) };
            item.Click += (_, _) =>
            {
                if (remember)
                    _lastCopyFormat = format;
                result.CopyAsCommand.Execute(format);
            };
            if (!item.IsEnabled)
            {
                ToolTip.SetTip(item, UiText.Get("results.copyAs.noKey"));
                ToolTip.SetShowOnDisabled(item, true);
            }

            return item;
        }

        var copyAs = new MenuItem { Header = UiText.Get("results.copyAs") };
        foreach (var (format, key) in CopyFormats)
            copyAs.Items.Add(Item(UiText.Get(key), format, true));
        var menu = new ContextMenu();
        menu.Items.Add(Item(UiText.Get("results.copy"), RowTextFormat.Tsv, false));
        menu.Items.Add(copyAs);
        AddKeyItems(menu, result, (int)ResultGrid.Canvas.PressedRow, ResultGrid.Canvas.PressedColumn);
        menu.Open(ResultGrid.Canvas);
    }

    // Ctrl+B: the same path as the cell button, from the active cell.
    private void OnForeignKeyKey()
    {
        var canvas = ResultGrid.Canvas;
        if (!canvas.Selection.HasSelection)
            return;
        var row = canvas.Selection.ActiveRow;
        var column = canvas.Selection.ActiveColumn;
        FollowAt(row, column, canvas.FollowAnchor(row, column) ?? new Point(48, 48));
    }

    // One key opens the referenced row; several open a menu under the button, one item per key.
    private void FollowAt(long row, int column, Point anchor)
    {
        if (_result is not { } result)
            return;
        var choices = result.FollowChoicesAt(row, column);
        if (choices.Count == 1)
        {
            result.OpenReferencedRowCommand.Execute(new KeyJump((int)row, choices[0]));
        }
        else if (choices.Count > 1)
        {
            var menu = new ContextMenu();
            foreach (var choice in choices)
            {
                // Avalonia reads "_" as an access key: double it.
                var item = new MenuItem { Header = ResultViewModel.FollowChoiceText(choice).Replace("_", "__") };
                item.Click += (_, _) => result.OpenReferencedRowCommand.Execute(new KeyJump((int)row, choice));
                menu.Items.Add(item);
            }

            var canvas = ResultGrid.Canvas;
            canvas.FollowMenuCell = (row, column);
            menu.Closed += (_, _) => canvas.FollowMenuCell = null;
            menu.PlacementTarget = canvas;
            menu.Placement = PlacementMode.Bottom;
            menu.PlacementRect = new Rect(anchor.X, anchor.Y - GridFollowButton.Width, GridFollowButton.Width, GridFollowButton.Width);
            menu.Open(canvas);
        }
    }

    // Go to referenced row (a submenu when several keys include the column) and Referencing rows >.
    private static void AddKeyItems(ContextMenu menu, ResultViewModel result, int row, int column)
    {
        var keys = result.ForeignKeysAt(column);
        var referencing = result.ReferencingTables(row);
        if (keys.Count > 0 || referencing.Count > 0)
            menu.Items.Add(new Separator());
        MenuItem Item(string text, KeyJump jump, IRelayCommand command)
        {
            var item = new MenuItem { Header = text, IsEnabled = result.CanFollow(jump) };
            item.Click += (_, _) => command.Execute(jump);
            return item;
        }

        if (keys.Count == 1)
        {
            menu.Items.Add(Item(UiText.Get("results.fk.goTo"), new KeyJump(row, keys[0]), result.OpenReferencedRowCommand));
        }
        else if (keys.Count > 1)
        {
            var sub = new MenuItem { Header = UiText.Get("results.fk.goTo") };
            foreach (var key in keys)
                sub.Items.Add(Item($"{key.ReferencedTable} ({string.Join(", ", key.Columns)})".Replace("_", "__"), new KeyJump(row, key), result.OpenReferencedRowCommand));
            menu.Items.Add(sub);
        }

        if (referencing.Count > 0)
        {
            var sub = new MenuItem { Header = UiText.Get("results.fk.referencing") };
            foreach (var r in referencing)
                sub.Items.Add(Item($"{r.Child.Name} ({string.Join(", ", r.Key.Columns)})".Replace("_", "__"), new KeyJump(row, r.Key, r.Child), result.OpenReferencingRowsCommand));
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
            _editor.PropertyChanged -= OnEditorPropertyChanged;
            _editor.Issues.CollectionChanged -= OnIssuesChanged;
        }

        _editor = _result?.Editor;
        ShowEditRow();
        PreviewSql.Command = _editor?.PreviewScriptCommand;
        Commit.Command = _editor?.CommitCommand;
        Discard.Command = _editor?.DiscardCommand;
        RefreshEditBar();
        if (_editor is null)
            return;
        _editor.PropertyChanged += OnEditorPropertyChanged;
        _editor.Issues.CollectionChanged += OnIssuesChanged;
    }

    private void OnEditorPropertyChanged(object? sender, PropertyChangedEventArgs e) => RefreshEditBar();

    private void OnIssuesChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e) => RefreshEditBar();

    private void RefreshEditBar()
    {
        ShowPending();
        RefreshRowButtons();
        EditBar.IsVisible = _editor?.HasPendingChanges == true;
        if (_editor is null)
            return;
        var count = _editor.PendingCount;
        EditStatus.Text = UiText.FormatPlural("results.pendingChanges", count);
        EditDetail.Text = DescribeChanges(_editor);
        var issues = _editor.Issues.Count;
        IssuesButton.IsVisible = issues > 0;
        IssuesButton.Content = $"⚠ {issues}";
        IssueList.ItemsSource = _editor.Issues.Select(i => new IssueItem(i, Describe(i))).ToList();
    }

    private static string DescribeChanges(ResultEditorViewModel editor)
    {
        var edits = ChangeSetBuilder.Build(editor.Grid, editor.Target).Edits;
        var parts = new List<string>(3);
        Add(parts, edits.Count(e => e.Edit is UpdateRow), "results.updates");
        Add(parts, edits.Count(e => e.Edit is InsertRow), "results.inserts");
        Add(parts, edits.Count(e => e.Edit is DeleteRow), "results.deletes");
        return string.Join(" · ", parts);

        static void Add(List<string> parts, int n, string key)
        {
            if (n > 0)
                parts.Add(UiText.FormatPlural(key, n));
        }
    }

    private static string Describe(EditIssue issue) =>
        IssueText.Describe(issue);

    private void OnIssueSelected(object? sender, SelectionChangedEventArgs e)
    {
        if (e.AddedItems.Count == 0 || e.AddedItems[0] is not IssueItem { Issue: var issue } || _editor is null || _result?.Selection is not { } selection)
            return;
        var columns = _editor.Grid.Columns;
        var column = issue.Column is null ? -1 : columns.ToList().FindIndex(c => c.Name == issue.Column);
        selection.SelectCell(issue.Row, Math.Max(column, 0), false);
        ResultGrid.Canvas.InvalidateVisual();
        IssuesButton.Flyout?.Hide();
    }

    private void BuildHeader()
    {
        AutomationProperties.SetName(GridToggle, UiText.Get("chart.grid"));
        AutomationProperties.SetName(ChartToggle, UiText.Get("chart.chart"));
        AutomationProperties.SetName(ExportButton, UiText.Get("results.export"));
        AutomationProperties.SetName(AddRow, UiText.Get("results.header.addRow"));
        AutomationProperties.SetName(DeleteRows, UiText.Get("results.header.delete"));
        AutomationProperties.SetName(RevertRows, UiText.Get("results.header.revert"));
        AutomationProperties.SetName(ViewMore, UiText.Get("results.header.more"));
        AutomationProperties.SetName(EditMore, UiText.Get("results.header.more"));
        ReasonText.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("SquillFg2Brush"));
        _moreCsv.Click += (_, _) => Export(new CsvResultExporter());
        _moreJson.Click += (_, _) => Export(new JsonResultExporter());
        _moreDelete.Click += OnDeleteRows;
        _moreRevert.Click += OnRevertRows;
        var viewMenu = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedRight };
        viewMenu.Items.Add(_moreCsv);
        viewMenu.Items.Add(_moreJson);
        ViewMore.Flyout = viewMenu;
        var editMenu = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedRight };
        editMenu.Items.Add(_moreDelete);
        editMenu.Items.Add(_moreRevert);
        EditMore.Flyout = editMenu;
        SetEditTips();
        ViewRow.SizeChanged += (_, _) => LayoutResultHeader();
    }

    private void SetEditTips()
    {
        ToolTip.SetTip(AddRow, ResultHeaderText.WithShortcut(UiText.Get("results.addRow"), KeymapInput.Display("grid.addRow")));
        ToolTip.SetTip(DeleteRows, ResultHeaderText.WithShortcut(UiText.Get("results.deleteRows"), KeymapInput.Display("grid.deleteRows")));
        ToolTip.SetTip(RevertRows, ResultHeaderText.WithShortcut(UiText.Get("results.revertRows"), ""));
    }

    private static double Wide(Control element)
    {
        var shown = element.IsVisible;
        element.IsVisible = true;
        element.Measure(Size.Infinity);
        var width = Math.Ceiling(element.DesiredSize.Width);
        element.IsVisible = shown;
        return width;
    }

    private static void ShowLabels(bool shown, params Control[] labels)
    {
        foreach (var label in labels)
            label.IsVisible = shown;
    }

    // Measures every group in both forms, each made visible first (an invisible control measures 0). LayoutResultHeader puts the real state back.
    private ResultHeaderWidths MeasureHeader()
    {
        var chip = 0.0;
        if (ResultTabs.SelectedItem is { } item && ResultTabs.ContainerFromItem(item) is Control container)
            chip = Wide(container);
        ShowLabels(true, GridLabel, ChartLabel, ExportLabel, ExportChevron);
        var toggleFull = Wide(ViewToggle);
        var exportFull = Wide(ExportButton);
        var searchFull = Math.Ceiling(ResultSearch.MeasureWidth(false));
        ShowLabels(false, GridLabel, ChartLabel, ExportLabel, ExportChevron);
        var toggleCompact = Wide(ViewToggle);
        var exportCompact = Wide(ExportButton);
        var searchCompact = Math.Ceiling(ResultSearch.MeasureWidth(true));
        var more = Wide(ViewMore);
        EditRowWidths? edit = null;
        if (_editShown && _editable)
        {
            DeleteRows.IsVisible = RevertRows.IsVisible = true;
            EditMore.IsVisible = false;
            ShowLabels(true, AddLabel, DeleteLabel, RevertLabel);
            var buttonsFull = Wide(EditButtons);
            ShowLabels(false, AddLabel, DeleteLabel, RevertLabel);
            edit = new EditRowWidths(Wide(StatePanel), Wide(KeyText), Wide(StateSeparator), buttonsFull, Wide(EditButtons), Wide(AddRow), Wide(PendingText));
        }

        return new ResultHeaderWidths(chip, toggleFull, toggleCompact, searchFull, searchCompact, exportFull, exportCompact, more, edit);
    }

    private void InvalidateHeader()
    {
        _headerWidths = null;
        LayoutResultHeader();
    }

    // Runs on every width change and after every change of a measured text: measure once, then only apply the level ResultHeaderLayout picks.
    private void LayoutResultHeader()
    {
        if (ViewRow.Bounds.Width <= 0)
            return;
        var widths = _headerWidths ??= MeasureHeader();
        var width = ViewRow.Bounds.Width;
        var level = ResultHeaderLayout.Choose(width, widths);
        var overflow = level == ResultHeaderLevel.Overflow;
        ShowLabels(level < ResultHeaderLevel.CompactViewToggle, GridLabel, ChartLabel);
        ShowLabels(level < ResultHeaderLevel.CompactViewTools, ExportLabel, ExportChevron);
        ResultSearch.SetCompact(level >= ResultHeaderLevel.CompactViewTools);
        ShowLabels(level < ResultHeaderLevel.CompactEditButtons, AddLabel, DeleteLabel, RevertLabel);
        ShowLabels(!overflow, ExportButton, DeleteRows, RevertRows);
        ShowLabels(overflow, ViewMore, EditMore);
        ShowLabels(_editable && level < ResultHeaderLevel.NoSecondaryText, KeyText, PendingText);
        ChipScroll.MaxWidth = Math.Max(widths.Chip, width - (ResultHeaderLayout.ViewRowWidth(widths, level) - widths.Chip));
    }

    private void RefreshRowButtons()
    {
        var controller = _result?.EditController;
        DeleteRows.IsEnabled = _moreDelete.IsEnabled = controller?.CanDeleteSelectedRows == true;
        RevertRows.IsEnabled = _moreRevert.IsEnabled = controller?.CanRevertSelectedRows == true;
    }

    private void OnSelectionChanged(object? sender, EventArgs e) => RefreshRowButtons();

    private void ShowPending()
    {
        var count = _editor?.PendingCount ?? 0;
        var text = ResultHeaderText.Pending(count);
        PendingText.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable(count > 0 ? "SquillInfoBrush" : "SquillFg2Brush"));
        if (PendingText.Text == text)
            return;
        PendingText.Text = text;
        InvalidateHeader();
    }

    private void ShowEditRow()
    {
        var isGrid = _result?.Kind == ResultKind.Grid;
        var filtered = _editor?.Grid.IsViewActive == true; // a filter, search or sort makes the grid read-only (ADR 0014)
        _editable = isGrid && _editor is not null && !filtered;
        var reason = isGrid && !_editable ? _result?.ReadOnlyReason : null;
        _editShown = _editable || reason is not (null or "loading");
        EditRow.IsVisible = _editShown;
        UnlockIcon.IsVisible = _editable;
        LockIcon.IsVisible = !_editable;
        StateText.Text = UiText.Get(_editable ? "results.header.editable" : "results.header.readOnly");
        StateText.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable(_editable ? "SquillFgBrush" : "SquillFg2Brush"));
        KeyText.Text = _editable ? ResultHeaderText.PrimaryKey(_editor!.Target.KeyColumns) : "";
        ReasonText.Text = _editable ? "" : reason ?? "";
        ToolTip.SetTip(ReasonText, ReasonText.Text.Length == 0 ? null : ReasonText.Text);
        ReasonText.IsVisible = ReasonText.Text.Length > 0;
        StateSeparator.IsVisible = EditButtons.IsVisible = _editable;
        ShowPending();
        RefreshRowButtons();
        InvalidateHeader();
    }

    private void OnAddRow(object? sender, RoutedEventArgs e) => _result?.EditController?.AddRow();

    private void OnDeleteRows(object? sender, RoutedEventArgs e) => _result?.EditController?.DeleteSelectedRows();

    private void OnRevertRows(object? sender, RoutedEventArgs e) => _result?.EditController?.RevertSelectedRows();

    private sealed record IssueItem(EditIssue Issue, string Text)
    {
        public override string ToString() => Text;
    }

    private void ShowGrid()
    {
        var result = _result;
        // Selection and controller first: assigning the data source clears the selection.
        ResultGrid.Selection = result?.Selection ?? new GridSelection();
        ResultGrid.EditController = result?.EditController;
        ResultGrid.DataSource = result?.DisplayGrid;
        Preview.Attach(result?.Preview);
    }

    // A closed pane gives its whole column back (the width the user dragged stays in Width, only the limits change).
    private void OnBusyChanged(object? sender, bool busy)
    {
        if (busy)
        {
            Busy.Show();
        }
        else
        {
            Busy.Hide();
        }
    }

    private void SyncPreviewColumn(bool open)
    {
        PreviewSplitter.IsVisible = open;
        var column = ResultBody.ColumnDefinitions[2];
        column.MinWidth = open ? 160 : 0;
        column.MaxWidth = open ? double.PositiveInfinity : 0;
    }

    private void OnExportCsv(object? sender, RoutedEventArgs e) => Export(new CsvResultExporter());

    private void OnExportJson(object? sender, RoutedEventArgs e) => Export(new JsonResultExporter());

    private void Export(IResultExporter exporter)
    {
        ExportButton.Flyout?.Hide();
        ViewMore.Flyout?.Hide();
        _tab?.SelectedResult?.ExportCommand.Execute(exporter);
    }
}
