using System.Collections.Specialized;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Squill.App.WinUI.Views;
using Squill.Presentation.Designer;
using Squill.Presentation.Activity;
using Squill.Presentation.Compare;
using Squill.Presentation.Diagram;
using Squill.Presentation.Panels;
using Squill.Presentation.Plans;
using Squill.Presentation.Security;
using Squill.Presentation.Workspace;

namespace Squill.App.WinUI;

/// <summary>The ER diagram and table designer tabs of the shell.</summary>
public sealed partial class MainWindow
{
    private readonly Dictionary<object, TabViewItem> _extraItems = [];

    private void AttachDiagrams(WorkspaceViewModel workspace)
    {
        workspace.Diagrams.CollectionChanged += OnExtraTabsChanged;
        workspace.Designers.CollectionChanged += OnExtraTabsChanged;
        workspace.Plans.CollectionChanged += OnExtraTabsChanged;
        workspace.Compares.CollectionChanged += OnExtraTabsChanged;
        workspace.DataCompares.CollectionChanged += OnExtraTabsChanged;
        workspace.Monitors.CollectionChanged += OnExtraTabsChanged;
        workspace.SecurityTabs.CollectionChanged += OnExtraTabsChanged;
        workspace.GitDiffs.CollectionChanged += OnExtraTabsChanged;
    }

    private void OnExtraTabsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        foreach (var old in e.OldItems ?? new List<object>())
        {
            if (_extraItems.Remove(old, out var item))
                Tabs.TabItems.Remove(item);
        }

        foreach (var added in e.NewItems ?? new List<object>())
        {
            if (added is SchemaCompareViewModel compare)
                compare.CopyRequested += CopyToClipboard;
            if (added is SessionsMonitorViewModel monitor)
                monitor.CopyRequested += CopyToClipboard;
            if (added is SecurityViewModel security)
                security.CopyRequested += CopyToClipboard;
            var item = TabHeader.Create(added);
            _extraItems[added] = item;
            Tabs.TabItems.Add(item);
        }

        if (e.OldItems is not null)
            ShowActiveTab();
    }

    private void SelectExtraTab(object viewModel)
    {
        if (_extraItems.TryGetValue(viewModel, out var item))
            Tabs.SelectedItem = item;
    }

    private void ShowQueryArea()
    {
        HideExtraAreas();
        TerminalArea.Visibility = Visibility.Collapsed;
        ActiveTabView.Visibility = Visibility.Visible;
    }

    private void HideExtraAreas()
    {
        DiagramArea.Visibility = Visibility.Collapsed;
        DesignerArea.Visibility = Visibility.Collapsed;
        PlanArea.Visibility = Visibility.Collapsed;
        CompareArea.Visibility = Visibility.Collapsed;
        DataCompareArea.Visibility = Visibility.Collapsed;
        MonitorArea.Visibility = Visibility.Collapsed;
        SecurityArea.Visibility = Visibility.Collapsed;
        GitDiffArea.Visibility = Visibility.Collapsed;
        Status.ShowPlan(null);
        Status.ShowCompare(null);
        Status.ShowMonitor(null);
        Status.ShowSecurity(null);
    }

    private void ShowDiagram(DiagramTabViewModel diagram)
    {
        ShowOnly(DiagramArea);
        DiagramArea.ViewModel = diagram;
    }

    private void ShowPlan(PlanTabViewModel plan)
    {
        ShowOnly(PlanArea);
        PlanArea.ViewModel = plan;
        Status.ShowPlan(plan);
    }

    private void ShowCompare(SchemaCompareViewModel compare)
    {
        ShowOnly(CompareArea);
        CompareArea.ViewModel = compare;
        Status.ShowCompare(compare);
    }

    private void ShowDataCompare(DataCompareViewModel compare)
    {
        ShowOnly(DataCompareArea);
        DataCompareArea.ViewModel = compare;
    }

    private void ShowGitDiff(GitDiffViewModel diff)
    {
        ShowOnly(GitDiffArea);
        GitDiffArea.ViewModel = diff;
    }

    private void ShowMonitor(SessionsMonitorViewModel monitor)
    {
        ShowOnly(MonitorArea);
        MonitorArea.ViewModel = monitor;
        Status.ShowMonitor(monitor);
    }

    private void ShowSecurity(SecurityViewModel security)
    {
        ShowOnly(SecurityArea);
        SecurityArea.ViewModel = security;
        Status.ShowSecurity(security);
    }

    private static void CopyToClipboard(string text)
    {
        var package = new Windows.ApplicationModel.DataTransfer.DataPackage();
        package.SetText(text);
        Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(package);
    }

    private void ShowDesigner(TableDesignerViewModel designer)
    {
        ShowOnly(DesignerArea);
        DesignerArea.ViewModel = designer;
    }


    private void ShowOnly(UIElement area)
    {
        ActiveTabView.Visibility = Visibility.Collapsed;
        TerminalArea.Visibility = Visibility.Collapsed;
        HideExtraAreas();
        area.Visibility = Visibility.Visible;
    }
}
