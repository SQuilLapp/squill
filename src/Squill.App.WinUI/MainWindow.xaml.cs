using System.Collections.Specialized;
using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Squill.App.WinUI.Controls;
using Squill.App.WinUI.Services;
using Squill.Presentation.Keymap;
using Squill.Presentation.Localization;
using Squill.App.WinUI.Views;
using Squill.Platform.Settings;
using Squill.Presentation;
using Squill.Presentation.Connections;
using Squill.Presentation.Designer;
using Squill.Presentation.Diagram;
using Squill.Presentation.Activity;
using Squill.Presentation.Compare;
using Squill.Presentation.Panels;
using Squill.Presentation.Plans;
using Squill.Presentation.Query;
using Squill.Presentation.Security;
using Squill.Presentation.Settings;
using Squill.Presentation.Terminal;
using Squill.Presentation.Updates;
using Squill.Presentation.Workspace;
using Windows.System;

namespace Squill.App.WinUI;

/// <summary>The workspace shell: title bar with menu, activity rail, sidebar, query tabs, editor with results, and status bar.</summary>
public sealed partial class MainWindow : Window
{
    private readonly Dictionary<QueryTabViewModel, TabViewItem> _items = [];
    private WorkspaceViewModel? _workspace;
    private SettingsViewModel? _settings;
    private AppServices? _services;
    private AboutWindow? _aboutWindow;
    private ConnectionEditorWindow? _editorWindow;
    private IDialogService? _dialogs;
    private SettingsWindow? _settingsWindow;
    private Splitter? _sidebarSplitter;
    private readonly AcceleratorSet _accelerators;
    private bool _syncing;
    private bool _closeConfirmed;
    private bool _askingToClose;

    /// <summary>Initializes the window and sets its icon.</summary>
    public MainWindow()
    {
        InitializeComponent();
        _accelerators = new AcceleratorSet(Root);
        RegisterAccelerators();
        InitializeChrome();
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "squill.ico"));
        AppWindow.Closing += OnAppWindowClosing;
        var splitter = new Splitter(true);
        _sidebarSplitter = splitter;
        Grid.SetRow(splitter, 2);
        Grid.SetColumn(splitter, 2);
        Root.Children.Add(splitter);
        // The right panel is resized like the left one; a hidden panel gives its whole column back (the dragged width is kept in Width).
        var propertiesSplitter = new Splitter(true) { ResizeBefore = false, Visibility = Visibility.Collapsed };
        Grid.SetRow(propertiesSplitter, 2);
        Grid.SetColumn(propertiesSplitter, 4);
        Root.Children.Add(propertiesSplitter);
        void SyncProperties()
        {
            var column = Root.ColumnDefinitions[5];
            var shown = Properties.Visibility == Visibility.Visible;
            propertiesSplitter.Visibility = Properties.Visibility;
            column.MinWidth = shown ? 120 : 0;
            column.MaxWidth = shown ? double.PositiveInfinity : 0;
        }

        Properties.RegisterPropertyChangedCallback(UIElement.VisibilityProperty, (_, _) => SyncProperties());
        SyncProperties();
    }

    /// <summary>Connects the window to the shared view-models and loads the saved connections and settings.</summary>
    /// <param name="services">The shared root view-models.</param>
    /// <param name="dataDirectory">The directory holding profiles, settings and history, opened from the File menu.</param>
    /// <param name="dialogs">The service that reports grid paste errors.</param>
    public void Attach(AppServices services, string dataDirectory, IDialogService dialogs)
    {
        ActiveTabView.Dialogs = dialogs;
        _dialogs = dialogs;
        _workspace = services.Workspace;
        _settings = services.Settings;
        _services = services;
        Views.AssistantPanel.OpenSettings = () => OpenSettings(assistantPage: true);
        _dataDirectory = dataDirectory;
        KeymapInput.Service = services.Keymap;
        KeymapInput.Changed += (_, _) => RefreshHints();
        _ = services.Keymap.LoadAsync(CancellationToken.None);
        _accelerators.Add("app.settings", () => OnSettingsClicked(null!, null!));
        services.Settings.ThemeChanged += (_, _) => ApplyTheme(services.Settings.Theme);
        services.Settings.LoadCommand.Execute(null);
        var loading = services.Workspace.ConnectionList.LoadCommand.ExecuteAsync(null);
        services.Workspace.ConnectionList.EditRequested += OnEditRequested;
        services.Workspace.Tabs.CollectionChanged += OnTabsChanged;
        services.Workspace.PropertyChanged += OnWorkspaceChanged;
        AttachDiagrams(services.Workspace);
        AttachTerminals(services.Workspace);
        Sidebar.Attach(services.Workspace, services.History, services.Snippets, services.Files);
        ActiveTabView.AttachPanels(services.History, services.Snippets);
        ActiveTabView.SetEnvironment(services.Workspace.ActiveEnvironment);
        Sidebar.SelectedNodeChanged += (_, node) => Properties.Show(node, services.Workspace);
        services.Workspace.Explorer.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == "SelectedNode" && services.Workspace.Explorer.SelectedNode is null)
                Properties.Show(null, services.Workspace); // the selected table left the tree (dropped)
        };
        Status.Attach(services.Workspace);
        AttachMenu(services.Workspace);
        AttachUpdates();
        AttachPalette(services.Workspace);
        AttachHome(services.Workspace, loading);
        _accelerators.Add("workspace.toggleProperties", () => services.Workspace.TogglePropertiesPanelCommand.Execute(null));
        RailProperties.Click += (_, _) => services.Workspace.TogglePropertiesPanelCommand.Execute(null);
        Properties.CloseRequested += (_, _) => services.Workspace.TogglePropertiesPanelCommand.Execute(null);
        services.Workspace.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(WorkspaceViewModel.IsPropertiesPanelClosed))
                SyncPropertiesPanel();
        };
    }

    private WorkspaceViewModel Workspace => _workspace!;

    // Every window shortcut is read from the keymap and rebuilt when the user changes it.
    private void RegisterAccelerators()
    {
        _accelerators.Add("query.run", a => OnRunAccelerator(null!, a));
        _accelerators.Add("query.runAlt", a => OnRunAccelerator(null!, a));
        _accelerators.Add("query.cancel", a => OnCancelAccelerator(null!, a));
        _accelerators.Add("query.format", a => OnFormatAccelerator(null!, a));
        _accelerators.Add("workspace.newTab", a => OnNewTabAccelerator(null!, a));
        _accelerators.Add("workspace.closeTab", a => OnCloseTabAccelerator(null!, a));
        _accelerators.Add("script.save", a => OnApplyDesignerAccelerator(null!, a));
        _accelerators.Add("script.saveAs", a => OnSaveAsAccelerator(null!, a));
        _accelerators.Add("script.open", a => OnOpenScriptAccelerator(null!, a));
        _accelerators.Add("query.explain", a => OnExplainAccelerator(null!, a));
        _accelerators.Add("query.analyze", a => OnAnalyzeAccelerator(null!, a));
        _accelerators.Add("query.commit", a => OnCommitAccelerator(null!, a));
        _accelerators.Add("query.rollback", a => OnRollbackAccelerator(null!, a));
        _accelerators.Add("assistant.toggle", () => _workspace?.ToggleAssistantCommand.Execute(null));
    }

    private void OnSettingsClicked(object sender, RoutedEventArgs e) => OpenSettings(assistantPage: false);

    internal void OpenSettings(bool assistantPage)
    {
        if (_settingsWindow is { } open)
        {
            if (assistantPage)
                open.ShowAssistantPage();
            open.Activate();
            return;
        }

        var window = new SettingsWindow(this, _settings!, _dataDirectory!, _services!.Updates, new KeymapViewModel(_services.Keymap), _services.Assistant, assistantPage);
        _settingsWindow = window;
        window.Closed += (_, _) =>
        {
            _settingsWindow = null;
            // The toolbar entry follows the switch of the settings page.
            _ = _workspace?.ActiveTab?.Assistant?.RefreshAsync();
        };
        window.Activate();
    }

    private async void OnReportIssueClicked(object sender, RoutedEventArgs e)
    {
        var report = IssueReport.Create(Squill.Core.AppVersion.Current, "WinUI", System.Runtime.InteropServices.RuntimeInformation.OSDescription, UiText.Language);
        var crashLog = Path.Combine(_dataDirectory!, "logs", "crash.log");
        if (Content is FrameworkElement root && await IssueReportDialog.ShowAsync(root, report, crashLog))
            await Launcher.LaunchUriAsync(new Uri(report.Url));
    }

    private void OnAboutClicked(object sender, RoutedEventArgs e)
    {
        if (_aboutWindow is { } open)
        {
            open.Activate();
            return;
        }

        var window = new AboutWindow(this, _services!.About);
        _aboutWindow = window;
        window.Closed += (_, _) => _aboutWindow = null;
        window.Activate();
    }

    private void ApplyTheme(ThemeMode mode)
    {
        Root.RequestedTheme = mode switch
        {
            ThemeMode.Light => ElementTheme.Light,
            ThemeMode.Dark => ElementTheme.Dark,
            _ => ElementTheme.Default,
        };
        // Hand-built visuals read tokens through this theme; Default follows the system one.
        Tokens.Active = Root.RequestedTheme == ElementTheme.Default ? Root.ActualTheme : Root.RequestedTheme;
        var custom = _settings?.ThemeOptions.FirstOrDefault(o => o.Name == _settings.CustomTheme)?.Result.Theme;
        if (ThemeOverrides.Apply(Application.Current.Resources, custom))
            RepaintTheme();
    }

    // Hand-drawn visuals repaint on ActualThemeChanged, so a flip to the other theme and back after the colours changed re-reads every token.
    private void RepaintTheme()
    {
        var wanted = Root.RequestedTheme;
        Root.RequestedTheme = Root.ActualTheme == ElementTheme.Light ? ElementTheme.Dark : ElementTheme.Light;
        Root.RequestedTheme = wanted;
        Tokens.Active = wanted == ElementTheme.Default ? Root.ActualTheme : wanted;
    }

    private void OnEditRequested(object? sender, ConnectionEditorViewModel editor)
    {
        if (_editorWindow is { } open)
        {
            open.SetEditor(editor);
            open.Activate();
            return;
        }

        var window = new ConnectionEditorWindow(this, Workspace.ConnectionList, editor);
        _editorWindow = window;
        // The editor is modal over this window: dialogs raised from it (password prompt, command confirmation, errors) must open over the editor, not hidden under it.
        if (_dialogs is WinUiDialogService host)
            host.Attach(window);
        window.Closed += (_, _) =>
        {
            _editorWindow = null;
            (_dialogs as WinUiDialogService)?.Attach(this);
        };
        window.Activate();
    }

    private void OnWorkspaceChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(WorkspaceViewModel.ActiveEnvironment):
                ActiveTabView.SetEnvironment(Workspace.ActiveEnvironment);
                break;
            case nameof(WorkspaceViewModel.ActiveTab):
                ShowActiveTab();
                break;
            case nameof(WorkspaceViewModel.ActiveDiagram) when Workspace.ActiveDiagram is { } diagram:
                SelectExtraTab(diagram);
                break;
            case nameof(WorkspaceViewModel.ActivePlan) when Workspace.ActivePlan is { } plan:
                SelectExtraTab(plan);
                break;
            case nameof(WorkspaceViewModel.ActiveMonitor) when Workspace.ActiveMonitor is { } monitor:
                SelectExtraTab(monitor);
                break;
            case nameof(WorkspaceViewModel.ActiveSecurity) when Workspace.ActiveSecurity is { } security:
                SelectExtraTab(security);
                break;
            case nameof(WorkspaceViewModel.ActiveGitDiff) when Workspace.ActiveGitDiff is { } gitDiff:
                SelectExtraTab(gitDiff);
                break;
            case nameof(WorkspaceViewModel.ActiveCompare) when Workspace.ActiveCompare is { } compare:
                SelectExtraTab(compare);
                break;
            case nameof(WorkspaceViewModel.ActiveDataCompare) when Workspace.ActiveDataCompare is { } dataCompare:
                SelectExtraTab(dataCompare);
                break;
            case nameof(WorkspaceViewModel.ActiveDesigner) when Workspace.ActiveDesigner is { } designer:
                SelectExtraTab(designer);
                break;
        }
    }

    private void ShowActiveTab()
    {
        var tab = Workspace.ActiveTab;
        _syncing = true;
        Tabs.SelectedItem = tab is not null && _items.TryGetValue(tab, out var item) ? item : null;
        _syncing = false;
        ShowQueryArea();
        ActiveTabView.Show(tab);
    }

    private void OnTabsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        foreach (var old in e.OldItems?.OfType<QueryTabViewModel>() ?? [])
        {
            if (_items.Remove(old, out var item))
                Tabs.TabItems.Remove(item);
        }

        foreach (var added in e.NewItems?.OfType<QueryTabViewModel>() ?? [])
        {
            var item = TabHeader.Create(added);
            _items[added] = item;
            Tabs.TabItems.Add(item);
        }

        ShowActiveTab();
    }

    private void OnTabSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing)
            return;
        Workspace.ShowTab((Tabs.SelectedItem as TabViewItem)?.Tag);
        switch ((Tabs.SelectedItem as TabViewItem)?.Tag)
        {
            case QueryTabViewModel tab:
                Workspace.ActiveTab = tab;
                Workspace.ActivePlan = null;
                ShowQueryArea();
                break;
            case DiagramTabViewModel diagram:
                Workspace.ActiveDiagram = diagram;
                ShowDiagram(diagram);
                break;
            case TableDesignerViewModel designer:
                Workspace.ActiveDesigner = designer;
                ShowDesigner(designer);
                break;
            case PlanTabViewModel plan:
                Workspace.ActivePlan = plan;
                ShowPlan(plan);
                break;
            case SchemaCompareViewModel compare:
                Workspace.ActiveCompare = compare;
                ShowCompare(compare);
                break;
            case DataCompareViewModel dataCompare:
                Workspace.ActiveDataCompare = dataCompare;
                ShowDataCompare(dataCompare);
                break;
            case SessionsMonitorViewModel monitor:
                Workspace.ActiveMonitor = monitor;
                ShowMonitor(monitor);
                break;
            case SecurityViewModel security:
                Workspace.ActiveSecurity = security;
                ShowSecurity(security);
                break;
            case GitDiffViewModel gitDiff:
                Workspace.ActiveGitDiff = gitDiff;
                ShowGitDiff(gitDiff);
                break;
            case TerminalTabViewModel terminal:
                ShowTerminal(terminal);
                break;
        }
    }

    private void OnTabCloseRequested(TabView sender, TabViewTabCloseRequestedEventArgs args)
    {
        if (args.Tab.Tag is QueryTabViewModel tab)
            Workspace.CloseTabCommand.Execute(tab);
        else if (args.Tab.Tag is TerminalTabViewModel terminal)
            Workspace.CloseTerminalCommand.Execute(terminal);
        else if (args.Tab.Tag is DiagramTabViewModel diagram)
            Workspace.CloseDiagramCommand.Execute(diagram);
        else if (args.Tab.Tag is PlanTabViewModel plan)
            plan.CloseCommand.Execute(null);
        else if (args.Tab.Tag is SchemaCompareViewModel compare)
            compare.CloseCommand.Execute(null);
        else if (args.Tab.Tag is DataCompareViewModel dataCompare)
            dataCompare.CloseCommand.Execute(null);
        else if (args.Tab.Tag is SessionsMonitorViewModel monitor)
            monitor.CloseCommand.Execute(null);
        else if (args.Tab.Tag is SecurityViewModel security)
            security.CloseCommand.Execute(null);
        else if (args.Tab.Tag is GitDiffViewModel gitDiff)
            Workspace.CloseGitDiffCommand.Execute(gitDiff);
        else if (args.Tab.Tag is TableDesignerViewModel designer)
            Workspace.CloseDesignerCommand.Execute(designer);
    }

    private void OnDiagramClicked(object sender, RoutedEventArgs e) => Workspace.OpenDiagramCommand.Execute(null);

    private void OnNewTableClicked(object sender, RoutedEventArgs e) => Workspace.NewTableCommand.Execute(null);

    private void OnOpenScriptClicked(object sender, RoutedEventArgs e) => Workspace.OpenScriptCommand.Execute(null);

    private void OnSaveClicked(object sender, RoutedEventArgs e) => Workspace.ActiveTab?.SaveCommand.Execute(null);

    private void OnSaveAsClicked(object sender, RoutedEventArgs e) => Workspace.ActiveTab?.SaveAsCommand.Execute(null);

    private void OnOpenScriptAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args) => Accelerate(args, () => OnOpenScriptClicked(sender, null!));

    private void OnSaveAsAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (ActiveTabView.Visibility == Visibility.Visible)
            Accelerate(args, () => OnSaveAsClicked(sender, null!));
    }

    private void OnApplyDesignerAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (DesignerArea.Visibility == Visibility.Visible)
            Accelerate(args, () => Workspace.ActiveDesigner?.ApplyCommand.Execute(null));
        else if (ActiveTabView.Visibility == Visibility.Visible)
            Accelerate(args, () => OnSaveClicked(sender, null!));
    }

    private void OnRunClicked(object sender, RoutedEventArgs e) => Workspace.ActiveTab?.RunCommand.Execute(null);

    private void OnRunAllClicked(object sender, RoutedEventArgs e) => Workspace.ActiveTab?.RunAllCommand.Execute(null);

    private void OnCancelClicked(object sender, RoutedEventArgs e) => Workspace.ActiveTab?.CancelCommand.Execute(null);

    private void OnFormatClicked(object sender, RoutedEventArgs e) => Workspace.ActiveTab?.FormatDocumentCommand.Execute(null);

    private void OnNewTabClicked(object sender, RoutedEventArgs e) => Workspace.NewTabCommand.Execute(null);

    private void OnCloseTabClicked(object sender, RoutedEventArgs e)
    {
        var selected = (Tabs.SelectedItem as TabViewItem)?.Tag;
        if (selected is TerminalTabViewModel terminal)
            Workspace.CloseTerminalCommand.Execute(terminal);
        else if (selected is DiagramTabViewModel diagram)
            Workspace.CloseDiagramCommand.Execute(diagram);
        else if (selected is PlanTabViewModel plan)
            plan.CloseCommand.Execute(null);
        else if (selected is SchemaCompareViewModel compare)
            compare.CloseCommand.Execute(null);
        else if (selected is DataCompareViewModel dataCompare)
            dataCompare.CloseCommand.Execute(null);
        else if (selected is SessionsMonitorViewModel monitor)
            monitor.CloseCommand.Execute(null);
        else if (selected is SecurityViewModel security)
            security.CloseCommand.Execute(null);
        else if (selected is GitDiffViewModel gitDiff)
            Workspace.CloseGitDiffCommand.Execute(gitDiff);
        else if (selected is TableDesignerViewModel designer)
            Workspace.CloseDesignerCommand.Execute(designer);
        else
            Workspace.CloseTabCommand.Execute(Workspace.ActiveTab);
    }

    private void OnRunAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args) => Accelerate(args, () => OnRunClicked(sender, null!));

    private void OnCancelAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args) => Accelerate(args, () => OnCancelClicked(sender, null!));

    private void OnFormatAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args) => Accelerate(args, () => OnFormatClicked(sender, null!));

    private void OnNewTabAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args) => Accelerate(args, () => OnNewTabClicked(sender, null!));

    private void OnCloseTabAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args) => Accelerate(args, () => OnCloseTabClicked(sender, null!));

    // Ctrl+E and Ctrl+Shift+E reach the plan commands only while a query tab or a plan tab is shown; elsewhere the keys stay free.
    private void OnExplainAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (PlanArea.Visibility == Visibility.Visible)
        {
            if (Workspace.ActivePlan is { Mode: Squill.Core.Plans.PlanMode.Estimated } plan)
                Accelerate(args, () => plan.RerunCommand.Execute(null));
        }
        else if (ActiveTabView.Visibility == Visibility.Visible)
            Accelerate(args, () => Workspace.ActiveTab?.ExplainCommand.Execute(null));
    }

    private void OnAnalyzeAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (PlanArea.Visibility == Visibility.Visible)
            Accelerate(args, () => Workspace.ActivePlan?.RerunCommand.Execute(null));
        else if (ActiveTabView.Visibility == Visibility.Visible)
            Accelerate(args, () => Workspace.ActiveTab?.AnalyzeCommand.Execute(null));
    }

    // An open transaction needs an answer before the window goes away: cancel this close, ask, and close again once the user decided.
    private async void OnAppWindowClosing(Microsoft.UI.Windowing.AppWindow sender, Microsoft.UI.Windowing.AppWindowClosingEventArgs args)
    {
        if (_closeConfirmed || _workspace is not { NeedsExitQuestion: true } workspace)
            return;
        args.Cancel = true;
        if (_askingToClose)
            return;
        _askingToClose = true;
        try
        {
            if (!await workspace.PrepareExitAsync(CancellationToken.None))
                return;
        }
        finally
        {
            _askingToClose = false;
        }

        _closeConfirmed = true;
        Close();
    }

    private void OnCommitAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (ActiveTabView.Visibility == Visibility.Visible && Workspace.ActiveTab is { } tab)
            Accelerate(args, () => { if (tab.CommitCommand.CanExecute(null)) tab.CommitCommand.Execute(null); });
    }

    private void OnRollbackAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (ActiveTabView.Visibility == Visibility.Visible && Workspace.ActiveTab is { } tab)
            Accelerate(args, () => { if (tab.RollbackCommand.CanExecute(null)) tab.RollbackCommand.Execute(null); });
    }

    private static void Accelerate(KeyboardAcceleratorInvokedEventArgs args, Action action)
    {
        action();
        args.Handled = true;
    }
}
