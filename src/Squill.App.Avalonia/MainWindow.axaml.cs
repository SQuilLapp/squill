using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.Input;
using Squill.App.Avalonia.Services;
using Squill.App.Avalonia.Views;
using Squill.Presentation;
using Squill.Presentation.Activity;
using Squill.Presentation.Compare;
using Squill.Presentation.Panels;
using Squill.Presentation.Designer;
using Squill.Presentation.Keymap;
using Squill.Presentation.Diagram;
using Squill.Presentation.Security;
using Squill.Presentation.Palette;
using Squill.Core.Plans;
using Squill.Presentation.Plans;
using Squill.Presentation.Query;
using Squill.Presentation.Localization;
using Squill.Presentation.Settings;
using Squill.Presentation.Terminal;
using Squill.Presentation.Updates;
using Squill.Presentation.Workspace;

namespace Squill.App.Avalonia;

/// <summary>The workspace shell: title bar with menu, activity rail, sidebar, query tabs, editor with results, and status bar.</summary>
public sealed partial class MainWindow : Window
{
    private SettingsViewModel? _settings;
    private string? _dataDirectory;
    private Squill.Presentation.Assistant.AssistantSettingsViewModel? _assistantSettings;
    private Squill.Presentation.Workspace.WorkspaceViewModel? _workspace;
    private Squill.Presentation.Keymap.KeymapService? _keymap;
    private WorkspaceTabList? _tabs;
    private bool _exitConfirmed;
    private bool _askingToExit;

    /// <summary>Creates the window.</summary>
    public MainWindow()
    {
        InitializeComponent();
        InitializeTitleLayout();
        InitializeMacChrome();
        Closing += OnWindowClosing;
        // Tunnelling: Ctrl+K (Cmd+K on macOS) is seen before the editor, the grid or the explorer can consume it.
        AddHandler(KeyDownEvent, OnPaletteKey, RoutingStrategies.Tunnel);
        RegisterKeys();
    }

    // Every window shortcut is read from the keymap and rebuilt when the user changes it; a key stays free while its command cannot run.
    private void RegisterKeys()
    {
        var keys = new KeyBindingSet(this);
        WorkspaceViewModel? Workspace() => DataContext as WorkspaceViewModel;
        // Ctrl+Enter in the assistant input builds the preview: the run shortcuts step aside while it has the focus.
        System.Windows.Input.ICommand? RunCommand() => Views.AssistantPanel.OwnsFocus(FocusManager?.GetFocusedElement()) ? null : Workspace()?.ActiveTab?.RunCommand;
        keys.AddCommand("query.run", RunCommand);
        keys.AddCommand("query.runAlt", RunCommand);
        keys.AddCommand("query.cancel", () => Workspace()?.ActiveTab?.CancelCommand);
        keys.AddCommand("query.format", () => Workspace()?.ActiveTab?.FormatDocumentCommand);
        keys.AddCommand("workspace.newTab", () => Workspace()?.NewTabCommand);
        keys.AddCommand("workspace.closeTab", () => Workspace()?.CloseTabCommand, () => Workspace()?.ActiveTab);
        keys.AddCommand("script.save", () => Workspace()?.ActiveDesigner?.ApplyCommand);
        keys.Add("script.save", () => RunFileCommand(q => q.SaveCommand));
        keys.Add("script.saveAs", () => RunFileCommand(q => q.SaveAsCommand));
        keys.Add("script.open", () => Workspace()?.OpenScriptCommand.Execute(null));
        keys.Add("app.settings", () => OpenSettings());
        keys.AddCommand("workspace.toggleProperties", () => Workspace()?.TogglePropertiesPanelCommand);
        keys.AddCommand("assistant.toggle", () => Workspace()?.ToggleAssistantCommand);
        keys.Add("query.explain", OnExplainKey);
        keys.Add("query.analyze", OnAnalyzeKey);
        keys.Add("query.commit", () => RunTransactionCommand(q => q.CommitCommand));
        keys.Add("query.rollback", () => RunTransactionCommand(q => q.RollbackCommand));
    }

    // Menu hints and the search chip follow the keymap; the macOS native menu is mirrored once, from these hints.
    private void ShowShortcuts()
    {
        void Hint(MenuItem item, string id) => item.InputGesture = KeymapInput.Gesture(id, forMenu: true);
        Hint(NewTabMenuItem, "workspace.newTab");
        Hint(OpenScriptMenuItem, "script.open");
        Hint(SaveMenuItem, "script.save");
        Hint(SaveAsMenuItem, "script.saveAs");
        Hint(CloseTabMenuItem, "workspace.closeTab");
        Hint(SettingsMenuItem, "app.settings");
        Hint(RunMenuItem, "query.run");
        Hint(FormatMenuItem, "query.format");
        KeymapInput.Show(PaletteChip, "palette.open");
    }

    // An open transaction needs an answer before the window goes away: cancel this close, ask, and close again once the user decided.
    private void OnWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        if (!NeedsExitQuestion())
            return;
        e.Cancel = true;
        _ = AskThenCloseAsync();
    }

    /// <summary>Asks about open transactions when the application is asked to quit (the macOS application-menu Quit does not always close the main window first).</summary>
    /// <param name="sender">The desktop lifetime.</param>
    /// <param name="e">The shutdown request; cancelled while the question is open.</param>
    internal void OnShutdownRequested(object? sender, ShutdownRequestedEventArgs e)
    {
        if (!NeedsExitQuestion())
            return;
        e.Cancel = true;
        _ = AskThenCloseAsync();
    }

    private bool NeedsExitQuestion() => !_exitConfirmed && DataContext is WorkspaceViewModel { NeedsExitQuestion: true };

    private async Task AskThenCloseAsync()
    {
        if (_askingToExit || DataContext is not WorkspaceViewModel workspace)
            return;
        _askingToExit = true;
        try
        {
            if (!await workspace.PrepareExitAsync(CancellationToken.None))
                return;
        }
        finally
        {
            _askingToExit = false;
        }

        _exitConfirmed = true;
        Close();
    }

    // Only while a query tab is active (the designer and the plan have their own Ctrl+S).
    private void RunFileCommand(Func<QueryTabViewModel, IAsyncRelayCommand> pick)
    {
        if (!NoQueryTabShown() && _tabs?.Selected?.Source is QueryTabViewModel query && pick(query) is { } command && command.CanExecute(null))
            command.Execute(null);
    }

    private bool NoQueryTabShown() => PlanArea.IsVisible || CompareArea.IsVisible || MonitorArea.IsVisible || SecurityArea.IsVisible || GitDiffArea.IsVisible || _tabs?.Selected?.Source is not QueryTabViewModel;

    private void RebuildRecentMenu(WorkspaceViewModel workspace)
    {
        RecentMenuItem.Items.Clear();
        foreach (var path in workspace.RecentFiles)
        {
            var item = new MenuItem { Header = path };
            item.Click += (_, _) => workspace.OpenRecentFileCommand.Execute(path);
            RecentMenuItem.Items.Add(item);
        }

        if (RecentMenuItem.Items.Count == 0)
            RecentMenuItem.Items.Add(new MenuItem { Header = UiText.Get("menu.noRecent"), IsEnabled = false });
    }

    // Only while a query tab is active (a plan tab or the designer has no transaction group).
    private void RunTransactionCommand(Func<QueryTabViewModel, IAsyncRelayCommand> pick)
    {
        if (!PlanArea.IsVisible && !CompareArea.IsVisible && !MonitorArea.IsVisible && !SecurityArea.IsVisible && !GitDiffArea.IsVisible && _tabs?.Selected?.Source is QueryTabViewModel { } query && pick(query) is { } command && command.CanExecute(null))
            command.Execute(null);
    }

    /// <summary>Connects the history, snippets and settings view-models and the data directory the File menu opens.</summary>
    /// <param name="services">The shared root view-models.</param>
    /// <param name="dataDirectory">The directory the File menu opens.</param>
    /// <param name="loading">The pending load of the connection list, awaited before the home page starts; <see langword="null"/> when it is already loaded.</param>
    public void Attach(AppServices services, string dataDirectory, Task? loading = null)
    {
        KeymapInput.Service = services.Keymap;
        KeymapInput.Follow(this, ShowShortcuts);
        _keymap = services.Keymap;
        _assistantSettings = services.Assistant;
        _workspace = services.Workspace;
        Views.AssistantPanel.OpenSettings = () => OpenSettings(assistantPage: true);
        _ = services.Keymap.LoadAsync(CancellationToken.None);
        Sidebar.Attach(services.History, services.Snippets, services.Files);
        ActiveTabView.AttachPanels(services.History, services.Snippets);
        services.Workspace.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(WorkspaceViewModel.ActiveEnvironment))
                ActiveTabView.SetEnvironment(services.Workspace.ActiveEnvironment);
        };
        ActiveTabView.SetEnvironment(services.Workspace.ActiveEnvironment);
        _tabs = new WorkspaceTabList(services.Workspace);
        TabStrip.ItemsSource = _tabs.Items;
        TabStrip.SelectionChanged += OnTabSelectionChanged;
        _tabs.PropertyChanged += OnTabsChanged;
        AttachTerminals(services.Workspace);
        Properties.CloseRequested += (_, _) => services.Workspace.TogglePropertiesPanelCommand.Execute(null);
        services.Workspace.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(WorkspaceViewModel.IsPropertiesPanelClosed))
                SyncPropertiesHost();
        };
        Sidebar.SelectedNodeChanged += (_, node) => Properties.Show(node, services.Workspace);
        services.Workspace.Explorer.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == "SelectedNode" && services.Workspace.Explorer.SelectedNode is null)
                Properties.Show(null, services.Workspace); // the selected table left the tree (dropped)
        };
        _dataDirectory = dataDirectory;
        _settings = services.Settings;
        _settings.PropertyChanged += OnSettingsPropertyChanged;
        ActiveTabView.EditorFontSize = _settings.EditorFontSize;
        AttachUpdates(services.Updates, services.About);
        InitializeMacMenu();
        services.Workspace.RecentFiles.CollectionChanged += (_, _) => RebuildRecentMenu(services.Workspace);
        RebuildRecentMenu(services.Workspace);
        AttachPalette(services.Workspace);
        AttachHome(services.Workspace, loading ?? Task.CompletedTask);
    }

    private void AttachPalette(WorkspaceViewModel workspace)
    {
        workspace.Palette.Registry.ShortcutOf = id => KeymapInput.Service.Display(id);
        var palette = new Controls.CommandPalette(workspace.Palette);
        RootGrid.Children.Add(palette);
        void Head(string id, string title, string category, string? shortcut, Action run) =>
            workspace.Palette.Registry.Add(new PaletteAction(id, title, category, shortcut, "action", () => true, _ =>
            {
                run();
                return ValueTask.CompletedTask;
            }));
        Head("app.settings", "palette.action.app.settings", "menu.tools", null, () => OpenSettings());
        Head("assistant.settings", "palette.action.assistant.settings", "menu.tools", null, () => OpenSettings(assistantPage: true));
        Head("workspace.toggleProperties", "palette.action.workspace.toggleProperties", "menu.view", null, () => workspace.TogglePropertiesPanelCommand.Execute(null));
        Head("app.newConnection", "palette.action.app.newConnection", "menu.database", null, () => workspace.ConnectionList.NewCommand.Execute(null));
        Head("app.importDBeaver", "palette.action.app.importDBeaver", "menu.database", null, () => workspace.ConnectionList.ImportDBeaverCommand.Execute(null));
        Head("app.checkUpdates", "palette.action.app.checkUpdates", "menu.help", null, () => OnCheckForUpdatesClicked(null, null!));
        Head("app.about", "palette.action.app.about", "menu.help", null, () => OnAboutClicked(null, null!));
        Head("app.openDataFolder", "palette.action.app.openDataFolder", "menu.file", null, () => OnOpenDataFolder(null, null!));
    }

    private void OnPaletteKey(object? sender, KeyEventArgs e)
    {
        if (!KeymapInput.Matches("palette.open", e, KeymapScope.Global) || DataContext is not WorkspaceViewModel { Palette: { } palette } workspace)
            return;
        if (palette.IsOpen)
            palette.Close();
        else
            workspace.OpenPaletteCommand.Execute(null);
        e.Handled = true;
    }

    private void OnCommandSearchPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is WorkspaceViewModel workspace)
            workspace.OpenPaletteCommand.Execute(null);
        e.Handled = true;
    }

    private void OnSettingsPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SettingsViewModel.EditorFontSize) && _settings is not null)
            ActiveTabView.EditorFontSize = _settings.EditorFontSize;
    }

    private void OpenSettings(bool assistantPage = false)
    {
        if (_settings is not null)
        {
            var window = new SettingsWindow { DataContext = _settings, DataDirectory = _dataDirectory, Updates = _updates, Keymap = _keymap is null ? null : new KeymapViewModel(_keymap), Assistant = _assistantSettings };
            // The toolbar entry follows the switch of the settings page.
            window.Closed += (_, _) => _ = _workspace?.ActiveTab?.Assistant?.RefreshAsync();
            window.Show(this);
            if (assistantPage)
                window.ShowAssistantPage();
        }
    }

    private void OnSettingsClicked(object? sender, RoutedEventArgs e) => OpenSettings();

    private void OnRailChecked(object? sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { IsChecked: true } rail)
            Sidebar.ShowPanel(rail == RailHistory ? SidebarPanel.History : rail == RailSnippets ? SidebarPanel.Snippets : rail == RailFiles ? SidebarPanel.Files : SidebarPanel.Explorer);
    }

    private async void OnReportIssueClicked(object? sender, RoutedEventArgs e)
    {
        var report = IssueReport.Create(Squill.Core.AppVersion.Current, "Avalonia", System.Runtime.InteropServices.RuntimeInformation.OSDescription, UiText.Language);
        if (await IssueReportWindow.ShowAsync(this, report, null))
            await Launcher.LaunchUriAsync(new Uri(report.Url));
    }

    private async void OnOpenDataFolder(object? sender, RoutedEventArgs e)
    {
        if (_dataDirectory is null)
            return;
        Directory.CreateDirectory(_dataDirectory);
        await Launcher.LaunchDirectoryInfoAsync(new DirectoryInfo(_dataDirectory));
    }

    private void OnTabSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_tabs is not null && TabStrip.SelectedItem is WorkspaceTab tab)
            _tabs.Selected = tab;
    }

    private void OnTabsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(WorkspaceTabList.Selected) || _tabs is null)
            return;
        TabStrip.SelectedItem = _tabs.Selected;
        ShowArea(_tabs.Selected?.Source);
    }

    // The query view always sits underneath; a diagram, plan, designer or terminal area overlays it.
    private void ShowArea(object? source)
    {
        TerminalArea.IsVisible = false;
        var diagram = source as DiagramTabViewModel;
        DiagramArea.DataContext = diagram;
        DiagramArea.IsVisible = diagram is not null;
        var plan = source as PlanTabViewModel;
        PlanArea.DataContext = plan;
        PlanArea.IsVisible = plan is not null;
        Status.ShowPlan(plan);
        var compare = source as SchemaCompareViewModel;
        CompareArea.DataContext = compare;
        CompareArea.IsVisible = compare is not null;
        Status.ShowCompare(compare);
        var dataCompare = source as DataCompareViewModel;
        DataCompareArea.DataContext = dataCompare;
        DataCompareArea.IsVisible = dataCompare is not null;
        var monitor = source as SessionsMonitorViewModel;
        MonitorArea.DataContext = monitor;
        MonitorArea.IsVisible = monitor is not null;
        Status.ShowMonitor(monitor);
        var security = source as SecurityViewModel;
        SecurityArea.DataContext = security;
        SecurityArea.IsVisible = security is not null;
        Status.ShowSecurity(security);
        var gitDiff = source as GitDiffViewModel;
        GitDiffArea.DataContext = gitDiff;
        GitDiffArea.IsVisible = gitDiff is not null;
        var designer = source as TableDesignerViewModel;
        DesignerArea.DataContext = designer;
        DesignerArea.IsVisible = designer is not null;
        if (source is TerminalTabViewModel terminal)
            ShowTerminal(terminal);
    }

    // Ctrl+E and Ctrl+Shift+E reach the plan commands only while a query tab or a plan tab is shown; elsewhere the keys stay free.
    private void OnExplainKey()
    {
        if (PlanArea.IsVisible)
        {
            if (PlanArea.DataContext is PlanTabViewModel { Mode: PlanMode.Estimated } plan)
                plan.RerunCommand.Execute(null);
        }
        else if (_tabs?.Selected?.Source is QueryTabViewModel query)
            query.ExplainCommand.Execute(null);
    }

    private void OnAnalyzeKey()
    {
        if (PlanArea.IsVisible)
            (PlanArea.DataContext as PlanTabViewModel)?.RerunCommand.Execute(null);
        else if (_tabs?.Selected?.Source is QueryTabViewModel query)
            query.AnalyzeCommand.Execute(null);
    }

    private void OnCloseTabClicked(object? sender, RoutedEventArgs e)
    {
        if (_tabs is not null && (sender as Control)?.DataContext is WorkspaceTab tab)
            _tabs.Close(tab);
    }
}