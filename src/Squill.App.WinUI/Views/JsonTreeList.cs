using System.Collections.ObjectModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Squill.Presentation.Localization;
using Squill.Presentation.Results;
using Windows.ApplicationModel.DataTransfer;
using Windows.System;

namespace Squill.App.WinUI.Views;

/// <summary>A JSON tree as a virtualized list of the visible rows (indent, chevron, key, coloured value), with a search box and the copy menu.</summary>
public sealed partial class JsonTreeList : UserControl
{
    private const double RowHeight = 24;
    private const double IndentWidth = 16;

    private readonly TextBox _search = new() { PlaceholderText = UiText.Get("json.search"), Height = 26, MinHeight = 26, MinWidth = 0, HorizontalAlignment = HorizontalAlignment.Stretch, Visibility = Visibility.Collapsed };
    private readonly TextBlock _hitsText = new() { FontSize = 12, Margin = new Thickness(12, 0, 12, 4), Visibility = Visibility.Collapsed };
    private readonly ListView _list = new() { SelectionMode = ListViewSelectionMode.Single, IsItemClickEnabled = false };
    private readonly ObservableCollection<JsonRow> _rows = [];
    private readonly Grid _root = new();
    private JsonTreeViewModel? _tree;
    private int _searchId;
    private IReadOnlyList<JsonSearchHit> _hits = [];
    private int _hitIndex = -1;
    private bool _syncing;

    /// <summary>Creates the empty tree list.</summary>
    public JsonTreeList()
    {
        _root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _root.RowDefinitions.Add(new RowDefinition());
        Grid.SetRow(_list, 1);
        _root.Children.Add(_hitsText);
        _root.Children.Add(_list);
        Content = _root;

        _list.ItemsSource = _rows;
        _list.ContainerContentChanging += OnContainerContentChanging;
        _list.SelectionChanged += (_, _) =>
        {
            if (!_syncing && _tree is not null)
                _tree.SelectedNode = (_list.SelectedItem as JsonRow)?.Node;
        };
        _list.KeyDown += OnListKeyDown;
        _list.RightTapped += (_, e) =>
        {
            if (e.OriginalSource is FrameworkElement { DataContext: JsonRow row })
                _list.SelectedItem = row;
        };
        _search.TextChanged += (_, _) => _ = RunSearchAsync();
        _search.KeyDown += (_, e) =>
        {
            if (e.Key == VirtualKey.Enter)
            {
                e.Handled = true;
                Step(Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down) ? -1 : 1);
            }
        };
        Paint();
        ActualThemeChanged += (_, _) =>
        {
            Paint();
            Reload();
        };
    }

    /// <summary>Gets the search box; the host places it in its own header so the list keeps the room.</summary>
    public TextBox SearchBox => _search;

    /// <summary>Shows a tree, or nothing when <see langword="null"/>.</summary>
    /// <param name="tree">The tree of the previewed value; it stays owned by the caller.</param>
    public void Attach(JsonTreeViewModel? tree)
    {
        if (ReferenceEquals(tree, _tree))
            return;
        _searchId++;
        if (_tree is not null)
            _tree.CopyRequested -= OnCopyRequested;
        _tree = tree;
        _hits = [];
        _hitIndex = -1;
        _hitsText.Visibility = Visibility.Collapsed;
        _search.Text = "";
        _rows.Clear();
        if (tree is not { Root: { } root })
            return;
        tree.CopyRequested += OnCopyRequested;
        _list.ContextFlyout = BuildMenu(tree);
        _rows.Add(NewRow(root, 0));
        Insert(0, root, 0);
    }

    private void Paint()
    {
        _list.Background = Tokens.Brush(this, "SquillBgBaseBrush");
        _hitsText.Foreground = Tokens.Brush(this, "SquillFg3Brush");
    }

    private static MenuFlyout BuildMenu(JsonTreeViewModel tree)
    {
        var menu = new MenuFlyout();
        menu.Items.Add(Item("json.copyValue", tree.CopyValueCommand));
        menu.Items.Add(Item("json.copyPath", tree.CopyPathCommand));
        menu.Items.Add(Item("json.copySubtree", tree.CopySubtreeCommand));
        return menu;

        static MenuFlyoutItem Item(string key, System.Windows.Input.ICommand command) => new() { Text = UiText.Get(key), Command = command };
    }

    private static void OnCopyRequested(object? sender, string text)
    {
        var package = new DataPackage();
        package.SetText(text);
        Clipboard.SetContent(package);
    }

    // Rebuilds the visible rows, for example after the theme changed, keeping the selection.
    private void Reload()
    {
        if (_tree?.Root is not { } root)
            return;
        var selected = (_list.SelectedItem as JsonRow)?.Node;
        _rows.Clear();
        _rows.Add(NewRow(root, 0));
        Insert(0, root, 0);
        Select(selected);
    }

    // Inserts the visible descendants of node (at depth) after the row at index.
    private void Insert(int index, JsonTreeNode node, int depth)
    {
        var at = index + 1;
        foreach (var row in Flatten(node, depth + 1))
            _rows.Insert(at++, row);
    }

    private IEnumerable<JsonRow> Flatten(JsonTreeNode node, int depth)
    {
        if (!node.IsExpanded)
            yield break;
        foreach (var child in node.Children)
        {
            yield return NewRow(child, depth);
            if (child is { HasChildren: true, IsExpanded: true })
            {
                foreach (var inner in Flatten(child, depth + 1))
                    yield return inner;
            }
        }
    }

    // Opens or closes the node of the row, or pages the list for a "show more" row.
    private void Toggle(JsonRow row, bool? expand = null)
    {
        var index = _rows.IndexOf(row);
        if (index < 0)
            return;
        if (row.Node.IsMoreRow)
        {
            var parent = index - 1;
            while (parent >= 0 && _rows[parent].Depth >= row.Depth)
                parent--;
            row.Node.ShowMore();
            Refresh(parent);
            return;
        }

        if (!row.Node.HasChildren || row.Node.IsExpanded == (expand ?? !row.Node.IsExpanded))
            return;
        row.Node.IsExpanded = expand ?? !row.Node.IsExpanded;
        var selected = _list.SelectedItem as JsonRow;
        Refresh(index);
        // Replacing the row repaints its chevron.
        var fresh = NewRow(row.Node, row.Depth);
        _rows[index] = fresh;
        if (ReferenceEquals(selected, row))
            Select(fresh);
    }

    // Replaces everything below the row at index by its current visible descendants.
    private void Refresh(int index)
    {
        var row = _rows[index];
        while (index + 1 < _rows.Count && _rows[index + 1].Depth > row.Depth)
            _rows.RemoveAt(index + 1);
        Insert(index, row.Node, row.Depth);
    }

    private void Select(JsonTreeNode? node)
    {
        _syncing = true;
        try
        {
            _list.SelectedItem = node is null ? null : _rows.FirstOrDefault(r => ReferenceEquals(r.Node, node));
            // Clearing and refilling the rows reset the selection (and the view-model's) to nothing.
            if (_tree is not null)
                _tree.SelectedNode = node;
        }
        finally
        {
            _syncing = false;
        }
    }

    private void Select(JsonRow row)
    {
        _syncing = true;
        try
        {
            _list.SelectedItem = row;
            if (_tree is not null)
                _tree.SelectedNode = row.Node;
        }
        finally
        {
            _syncing = false;
        }
    }

    private void OnListKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (_list.SelectedItem is not JsonRow row)
            return;
        switch (e.Key)
        {
            case VirtualKey.Right:
                Toggle(row, true);
                e.Handled = true;
                break;
            case VirtualKey.Left:
                Toggle(row, false);
                e.Handled = true;
                break;
            case VirtualKey.Enter:
                Toggle(row);
                e.Handled = true;
                break;
        }
    }

    private async Task RunSearchAsync()
    {
        var id = ++_searchId;
        _hits = [];
        _hitIndex = -1;
        var query = _search.Text;
        if (_tree is null || query.Length == 0)
        {
            _hitsText.Visibility = Visibility.Collapsed;
            return;
        }

        // Waits for a pause in typing; a newer search makes this one stale.
        await Task.Delay(250);
        if (id != _searchId)
            return;
        var tree = _tree;
        {
            var result = await tree.SearchAsync(query);
            if (id != _searchId)
                return;
            _hits = result.Hits;
            _hitsText.Text = result.Hits.Count == 0 ? UiText.Get("json.noHits") : UiText.Format(result.IsCapped ? "json.hitsCapped" : "json.hits", result.Hits.Count);
            _hitsText.Visibility = Visibility.Visible;
            Step(1);
        }
    }

    // Goes to the next (or previous) hit: opens its path and scrolls to it.
    private void Step(int delta)
    {
        if (_tree is null || _hits.Count == 0)
            return;
        _hitIndex = ((_hitIndex + delta) % _hits.Count + _hits.Count) % _hits.Count;
        if (_tree.Reveal(_hits[_hitIndex]) is not { } node || _tree.Root is not { } root)
            return;
        _rows.Clear();
        _rows.Add(NewRow(root, 0));
        Insert(0, root, 0);
        Select(node);
        if (_list.SelectedItem is { } row)
            _list.ScrollIntoView(row, ScrollIntoViewAlignment.Leading);
    }

    private void OnContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
    {
        if (args.InRecycleQueue || args.Item is not JsonRow row)
            return;
        args.ItemContainer.MinHeight = RowHeight;
        args.ItemContainer.Padding = new Thickness(0);
        AutomationProperties.SetName(args.ItemContainer, row.Node.IsMoreRow ? row.Node.MoreText : row.Node.Key + " " + row.Node.Preview);
    }

    private JsonRow NewRow(JsonTreeNode node, int depth)
    {
        var row = new JsonRow(node, depth);
        Build(row);
        return row;
    }

    private void Build(JsonRow row)
    {
        var node = row.Node;
        var panel = row;
        panel.Orientation = Orientation.Horizontal;
        panel.Height = RowHeight;
        panel.Padding = new Thickness(row.Depth * IndentWidth + 4, 0, 8, 0);
        panel.DataContext = row;
        panel.Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        var mono = (FontFamily)Application.Current.Resources["SquillFontMono"];
        if (node.IsMoreRow)
        {
            var more = new TextBlock { FontFamily = mono, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(IndentWidth, 0, 0, 0) };
            more.Text = node.MoreText;
            more.Foreground = Tokens.Brush(this, "SquillAccentTextBrush");
            panel.Children.Add(more);
            panel.Tapped += (_, _) => Toggle(row);
            return;
        }

        var chevron = new FontIcon
        {
            Glyph = node.HasChildren ? (node.IsExpanded ? "" : "") : "",
            FontSize = 10,
            Width = IndentWidth,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = Tokens.Brush(this, "SquillFg3Brush"),
        };
        panel.Children.Add(chevron);
        var key = new TextBlock { FontFamily = mono, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
        key.Text = node.Key;
        key.Foreground = Tokens.Brush(this, "SquillFgBrush");
        panel.Children.Add(key);
        panel.Children.Add(new TextBlock
        {
            Text = node.Preview,
            FontFamily = mono,
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center,
            MaxLines = 1,
            TextWrapping = TextWrapping.NoWrap,
            Foreground = Tokens.Brush(this, KindBrush(node.Kind)),
        });
        chevron.Tapped += (_, e) =>
        {
            e.Handled = true;
            Toggle(row);
        };
        panel.DoubleTapped += (_, _) => Toggle(row);
    }

    private static string KindBrush(JsonTreeNodeKind kind) => kind switch
    {
        JsonTreeNodeKind.StringValue => "SquillSynStringBrush",
        JsonTreeNodeKind.NumberValue => "SquillSynNumberBrush",
        JsonTreeNodeKind.BoolValue => "SquillSynKeywordBrush",
        JsonTreeNodeKind.NullValue => "SquillCellNullBrush",
        _ => "SquillFg3Brush",
    };

    // One visible row and its own content (no item template in code); a new instance replaces the old one when the chevron changes.
    private sealed partial class JsonRow(JsonTreeNode node, int depth) : StackPanel
    {
        /// <summary>Gets the node the row shows.</summary>
        public JsonTreeNode Node { get; } = node;

        /// <summary>Gets the nesting level, 0 for the root.</summary>
        public int Depth { get; } = depth;
    }
}
