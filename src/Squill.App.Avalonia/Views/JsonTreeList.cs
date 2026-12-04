using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Squill.Presentation.Localization;
using Squill.Presentation.Results;

namespace Squill.App.Avalonia.Views;

/// <summary>A JSON tree as a virtualized list of the visible rows (indent, chevron, key, coloured value), with a search box and the copy menu.</summary>
public sealed class JsonTreeList : Border
{
    private const double RowHeight = 24;
    private const double IndentWidth = 16;

    private readonly TextBox _search = new() { PlaceholderText = UiText.Get("json.search"), Height = 26, MinHeight = 26, MinWidth = 0, HorizontalAlignment = HorizontalAlignment.Stretch, IsVisible = false };
    private readonly TextBlock _hitsText = new() { FontSize = 12, Margin = new Thickness(12, 4), IsVisible = false };
    private readonly ListBox _list = new() { SelectionMode = SelectionMode.Single, BorderThickness = new Thickness(0) };
    private ObservableCollection<JsonRow> _rows = [];
    private JsonTreeViewModel? _tree;
    private int _searchId;
    private IReadOnlyList<JsonSearchHit> _hits = [];
    private int _hitIndex = -1;
    private bool _syncing;

    /// <summary>Creates the empty tree list.</summary>
    public JsonTreeList()
    {
        this.Bind(BackgroundProperty, this.GetResourceObservable("SquillBgBaseBrush"));
        _list.Bind(TemplatedControl.BackgroundProperty, _list.GetResourceObservable("SquillBgBaseBrush"));
        _hitsText.Bind(TextBlock.ForegroundProperty, _hitsText.GetResourceObservable("SquillFg3Brush"));
        var dock = new DockPanel();
        DockPanel.SetDock(_hitsText, Dock.Top);
        dock.Children.Add(_hitsText);
        dock.Children.Add(_list);
        Child = dock;

        _list.ItemsSource = _rows;
        _list.ItemTemplate = new FuncDataTemplate<JsonRow>((row, _) => row is null ? null : Build(row));
        _list.ContainerPrepared += (_, e) =>
        {
            if (e.Container is ListBoxItem item)
            {
                item.Padding = new Thickness(0);
                item.MinHeight = RowHeight;
                item.Height = RowHeight;
            }
        };
        _list.SelectionChanged += (_, _) =>
        {
            if (!_syncing && _tree is not null)
                _tree.SelectedNode = (_list.SelectedItem as JsonRow)?.Node;
        };
        _list.AddHandler(KeyDownEvent, OnListKeyDown, global::Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);
        _list.DoubleTapped += (_, _) =>
        {
            if (_list.SelectedItem is JsonRow row)
                Toggle(row);
        };
        _search.TextChanged += (_, _) => _ = RunSearchAsync();
        _search.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                Step(e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? -1 : 1);
            }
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
        _hitsText.IsVisible = false;
        _search.Text = "";
        if (tree is not { Root: { } root })
        {
            SetRows([]);
            return;
        }

        tree.CopyRequested += OnCopyRequested;
        _list.ContextMenu = BuildMenu(tree);
        SetRows(Visible(root));
    }

    private static ContextMenu BuildMenu(JsonTreeViewModel tree) => new()
    {
        ItemsSource = new[]
        {
            Item("json.copyValue", tree.CopyValueCommand),
            Item("json.copyPath", tree.CopyPathCommand),
            Item("json.copySubtree", tree.CopySubtreeCommand),
        },
    };

    private static MenuItem Item(string key, System.Windows.Input.ICommand command) => new() { Header = new TextBlock { Text = UiText.Get(key) }, Command = command };

    private void OnCopyRequested(object? sender, string text)
    {
        if (TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
            _ = clipboard.SetTextAsync(text);
    }

    private void SetRows(List<JsonRow> rows)
    {
        _syncing = true;
        try
        {
            _rows = new ObservableCollection<JsonRow>(rows);
            _list.ItemsSource = _rows;
            if (_tree is not null)
                _tree.SelectedNode = null;
        }
        finally
        {
            _syncing = false;
        }
    }

    private static List<JsonRow> Visible(JsonTreeNode root)
    {
        var rows = new List<JsonRow> { new(root, 0) };
        Flatten(rows, root, 1);
        return rows;
    }

    private static void Flatten(List<JsonRow> rows, JsonTreeNode node, int depth)
    {
        if (!node.IsExpanded)
            return;
        foreach (var child in node.Children)
        {
            rows.Add(new JsonRow(child, depth));
            if (child is { HasChildren: true, IsExpanded: true })
                Flatten(rows, child, depth + 1);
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
            var owner = _rows[parent].Node;
            var before = owner.Children.Count - 1;
            row.Node.ShowMore();
            // Only the new rows are added, so the list keeps its scroll position.
            _rows.RemoveAt(index);
            var at = index;
            foreach (var child in owner.Children.Skip(before))
                _rows.Insert(at++, new JsonRow(child, row.Depth));
            if (index < _rows.Count)
            {
                var first = _rows[index];
                Select(first);
                // The list may jump back to the top when its last row goes away.
                Dispatcher.UIThread.Post(() => _list.ScrollIntoView(first), DispatcherPriority.Loaded);
            }

            return;
        }

        if (!row.Node.HasChildren || row.Node.IsExpanded == (expand ?? !row.Node.IsExpanded))
            return;
        row.Node.IsExpanded = expand ?? !row.Node.IsExpanded;
        var selected = _list.SelectedItem as JsonRow;
        Refresh(index);
        // Replacing the row repaints its chevron.
        var fresh = new JsonRow(row.Node, row.Depth);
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
        var below = new List<JsonRow>();
        Flatten(below, row.Node, row.Depth + 1);
        var at = index + 1;
        foreach (var r in below)
            _rows.Insert(at++, r);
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

    private void OnListKeyDown(object? sender, KeyEventArgs e)
    {
        if (_list.SelectedItem is not JsonRow row)
            return;
        switch (e.Key)
        {
            case Key.Right:
                Toggle(row, true);
                e.Handled = true;
                break;
            case Key.Left:
                Toggle(row, false);
                e.Handled = true;
                break;
            case Key.Enter:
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
        var query = _search.Text ?? "";
        if (_tree is null || query.Length == 0)
        {
            _hitsText.IsVisible = false;
            return;
        }

        // Waits for a pause in typing; a newer search makes this one stale.
        await Task.Delay(250);
        if (id != _searchId)
            return;
        var result = await _tree.SearchAsync(query);
        if (id != _searchId)
            return;
        _hits = result.Hits;
        _hitsText.Text = result.Hits.Count == 0 ? UiText.Get("json.noHits") : UiText.Format(result.IsCapped ? "json.hitsCapped" : "json.hits", result.Hits.Count);
        _hitsText.IsVisible = true;
        Step(1);
    }

    // Goes to the next (or previous) hit: opens its path and scrolls to it.
    private void Step(int delta)
    {
        if (_tree is null || _hits.Count == 0)
            return;
        _hitIndex = ((_hitIndex + delta) % _hits.Count + _hits.Count) % _hits.Count;
        if (_tree.Reveal(_hits[_hitIndex]) is not { } node || _tree.Root is not { } root)
            return;
        var rows = Visible(root);
        SetRows(rows);
        var found = rows.FirstOrDefault(r => ReferenceEquals(r.Node, node));
        if (found is null)
            return;
        Select(found);
        Dispatcher.UIThread.Post(() => _list.ScrollIntoView(found), DispatcherPriority.Loaded);
    }

    private StackPanel Build(JsonRow row)
    {
        var node = row.Node;
        var panel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Height = RowHeight,
            Margin = new Thickness(row.Depth * IndentWidth + 4, 0, 8, 0),
            Background = Brushes.Transparent,
        };
        AutomationProperties.SetName(panel, node.IsMoreRow ? node.MoreText : node.Key + " " + node.Preview);
        if (node.IsMoreRow)
        {
            var more = Mono(node.MoreText, "SquillAccentTextBrush");
            more.Margin = new Thickness(IndentWidth, 0, 0, 0);
            panel.Children.Add(more);
            panel.PointerReleased += (_, e) =>
            {
                if (e.InitialPressMouseButton == MouseButton.Left)
                    Toggle(row);
            };
            return panel;
        }

        var chevron = Mono(node.HasChildren ? (node.IsExpanded ? "▾" : "▸") : "", "SquillFg3Brush");
        chevron.Width = IndentWidth;
        panel.Children.Add(chevron);
        var key = Mono(node.Key, "SquillFgBrush");
        key.Margin = new Thickness(0, 0, 6, 0);
        panel.Children.Add(key);
        panel.Children.Add(Mono(node.Preview, KindBrush(node.Kind)));
        // On release, so the press still selects the row and gives the list the focus.
        chevron.PointerReleased += (_, e) =>
        {
            if (e.InitialPressMouseButton == MouseButton.Left)
                Toggle(row);
        };
        return panel;
    }

    // A one-line mono TextBlock; its text is a TextBlock content, so an underscore is not taken as an access key.
    private static TextBlock Mono(string text, string brush)
    {
        var block = new TextBlock { Text = text, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, MaxLines = 1, TextWrapping = TextWrapping.NoWrap };
        block.Bind(TextBlock.FontFamilyProperty, block.GetResourceObservable("SquillFontMono"));
        block.Bind(TextBlock.ForegroundProperty, block.GetResourceObservable(brush));
        return block;
    }

    private static string KindBrush(JsonTreeNodeKind kind) => kind switch
    {
        JsonTreeNodeKind.StringValue => "SquillSynStringBrush",
        JsonTreeNodeKind.NumberValue => "SquillSynNumberBrush",
        JsonTreeNodeKind.BoolValue => "SquillSynKeywordBrush",
        JsonTreeNodeKind.NullValue => "SquillCellNullBrush",
        _ => "SquillFg3Brush",
    };

    // One visible row; a new instance replaces the old one when the chevron changes.
    private sealed class JsonRow(JsonTreeNode node, int depth)
    {
        /// <summary>Gets the node the row shows.</summary>
        public JsonTreeNode Node { get; } = node;

        /// <summary>Gets the nesting level, 0 for the root.</summary>
        public int Depth { get; } = depth;
    }
}
