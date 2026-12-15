using System.Collections.Specialized;
using System.ComponentModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Squill.App.Avalonia.Controls;
using Squill.Platform.Assistant;
using Squill.Presentation.Assistant;
using Squill.Presentation.Compare;
using Squill.Presentation.Localization;
using Path = Avalonia.Controls.Shapes.Path;

namespace Squill.App.Avalonia.Views;

/// <summary>The AI assistant panel docked on the right of a query tab: header, conversation, context chips, multi-line input and token line.</summary>
internal sealed class AssistantPanel : Border
{
    private readonly TextBox _prompt = new()
    {
        PlaceholderText = UiText.Get("assistant.promptHint"),
        AcceptsReturn = true,
        TextWrapping = TextWrapping.Wrap,
        MinHeight = 64,
        MaxHeight = 140,
    };

    private readonly Button _send = new() { Classes = { "primary" }, Content = UiText.Get("assistant.send"), VerticalAlignment = VerticalAlignment.Bottom };
    private readonly Button _stop = new() { Content = UiText.Get("editor.stop"), VerticalAlignment = VerticalAlignment.Bottom, IsVisible = false };
    private readonly Button _explain = new() { Classes = { "ghost" }, Content = UiText.Get("assistant.explain"), IsVisible = false };
    private readonly Button _fix = new() { Classes = { "ghost" }, Content = UiText.Get("assistant.fix"), IsVisible = false };
    private readonly Button _setUp = new() { Classes = { "primary" }, Content = UiText.Get("assistant.setUp"), HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBlock _provider = new() { FontSize = 12, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _reason = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _error = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(12, 4, 12, 0), IsVisible = false };
    private readonly TextBlock _status = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(12, 0, 12, 8), IsVisible = false };
    private readonly TextBlock _schemaText = new() { FontSize = 12 };
    private readonly TextBlock _sampleText = new() { FontSize = 12, Text = UiText.Get("assistant.chip.sampleRows") };
    private readonly Path _sampleCheck = new() { Width = 12, Height = 12, IsVisible = false };
    private readonly Border _schemaChip = new() { CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Padding = new Thickness(10, 2) };
    private readonly Button _sampleChip = new() { CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Padding = new Thickness(10, 2), MinHeight = 0, MinWidth = 0, IsVisible = false };
    private readonly StackPanel _conversation = new() { Spacing = 10, Margin = new Thickness(12, 8) };
    private readonly ScrollViewer _scroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private readonly StackPanel _notReady = new() { Spacing = 12, Margin = new Thickness(14, 16) };
    private readonly WrapPanel _chips = new() { Margin = new Thickness(12, 4), ItemSpacing = 6, LineSpacing = 4 };
    private readonly Grid _input = new() { Margin = new Thickness(12, 4), ColumnSpacing = 8 };
    private readonly List<Border> _bubbles = [];
    private AssistantViewModel? _vm;
    private bool _previewOpen;

    /// <summary>Gets or sets what the settings button and <c>Set up...</c> do; the main window opens the settings.</summary>
    public static Action? OpenSettings { get; set; }

    /// <summary>Creates the hidden panel.</summary>
    public AssistantPanel()
    {
        IsVisible = false;
        BorderThickness = new Thickness(1, 0, 0, 0);
        Themed(this, BackgroundProperty, "SquillBgSurfaceBrush");
        Themed(this, BorderBrushProperty, "SquillBorderBrush");
        Themed(_provider, TextBlock.ForegroundProperty, "SquillFg2Brush");
        Themed(_reason, TextBlock.ForegroundProperty, "SquillFg2Brush");
        Themed(_status, TextBlock.ForegroundProperty, "SquillFg2Brush");
        Themed(_sampleText, TextBlock.ForegroundProperty, "SquillFg2Brush");
        Themed(_error, TextBlock.ForegroundProperty, "SquillDangerBrush");
        Themed(_sampleChip, TemplatedControl.BorderBrushProperty, "SquillBorderBrush");
        _sampleCheck.Classes.Add("icon");
        _sampleCheck.Bind(Path.DataProperty, this.GetResourceObservable("SquillIconCheck"));
        _scroll.Content = _conversation;
        _scroll.SizeChanged += (_, _) => SizeBubbles();

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        buttons.Children.Add(IconButton("SquillIconPlus", "assistant.newConversation", () => _vm?.Clear()));
        buttons.Children.Add(IconButton("SquillIconSettings", "assistant.settings", () => OpenSettings?.Invoke()));
        buttons.Children.Add(IconButton("SquillIconClose", "preview.close", Close));
        var title = new TextBlock { Text = UiText.Get("assistant.title"), FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        Themed(title, TextBlock.ForegroundProperty, "SquillFgBrush");
        var header = new Border { Height = 40, Padding = new Thickness(14, 0, 8, 0), BorderThickness = new Thickness(0, 0, 0, 1) };
        Themed(header, BorderBrushProperty, "SquillBorderSubtleBrush");
        var headerRow = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(buttons, Dock.Right);
        headerRow.Children.Add(buttons);
        headerRow.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { title, _provider } });
        header.Child = headerRow;

        _notReady.Children.Add(_reason);
        _notReady.Children.Add(_setUp);
        _schemaChip.Child = _schemaText;
        _sampleChip.Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { _sampleCheck, _sampleText } };
        ToolTip.SetTip(_sampleChip, UiText.Get("assistant.sampleRowsTip"));
        _chips.Children.Add(_schemaChip);
        _chips.Children.Add(_sampleChip);
        _chips.Children.Add(_explain);
        _chips.Children.Add(_fix);
        _input.ColumnDefinitions.Add(new ColumnDefinition());
        _input.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        var sendHost = new Grid { Children = { _send, _stop } };
        Grid.SetColumn(sendHost, 1);
        _input.Children.Add(_prompt);
        _input.Children.Add(sendHost);
        AutomationProperties.SetName(_prompt, UiText.Get("assistant.input"));

        var root = new Grid { RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(), new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto) } };
        Grid.SetRow(_notReady, 1);
        Grid.SetRow(_scroll, 1);
        Grid.SetRow(_chips, 2);
        Grid.SetRow(_error, 3);
        Grid.SetRow(_input, 4);
        Grid.SetRow(_status, 5);
        foreach (var part in new Control[] { header, _notReady, _scroll, _chips, _error, _input, _status })
            root.Children.Add(part);
        Child = root;

        _sampleChip.Click += (_, _) =>
        {
            if (_vm is not null)
                _vm.IncludeSampleRows = !_vm.IncludeSampleRows;
        };
        _send.Click += async (_, _) => await PrepareAsync(AssistantAction.Generate);
        _explain.Click += async (_, _) => await PrepareAsync(AssistantAction.Explain);
        _fix.Click += async (_, _) => await PrepareAsync(AssistantAction.Fix);
        _stop.Click += (_, _) => _vm?.Cancel();
        _setUp.Click += (_, _) => OpenSettings?.Invoke();
        // Enter is a new line; only Ctrl+Enter builds the preview, and nothing is sent without the Send button of the dialog.
        // The tunnel handler runs before the window-level Ctrl+Enter bindings (run the query, test the connection).
        _prompt.AddHandler(KeyDownEvent, OnPromptKeyDown, RoutingStrategies.Tunnel);
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                Close();
            }
        };
    }

    /// <summary>Follows the assistant of another tab, or none when <see langword="null"/>.</summary>
    /// <param name="vm">The assistant whose state this panel shows.</param>
    public void Attach(AssistantViewModel? vm)
    {
        if (_vm is not null)
        {
            _vm.PropertyChanged -= OnChanged;
            _vm.Entries.CollectionChanged -= OnEntriesChanged;
        }

        _vm = vm;
        if (vm is not null)
        {
            vm.PropertyChanged += OnChanged;
            vm.Entries.CollectionChanged += OnEntriesChanged;
            _ = vm.RefreshAsync();
        }

        _prompt.Text = vm?.Prompt ?? "";
        BuildConversation(scrollToEnd: true);
        Refresh();
    }

    /// <summary>Tells whether the focused element is inside an assistant panel, where Ctrl+Enter builds the preview instead of running the query.</summary>
    /// <param name="focused">The element that has the keyboard focus, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when it is a descendant of an <see cref="AssistantPanel"/>.</returns>
    public static bool OwnsFocus(IInputElement? focused) => focused is Visual visual && visual.FindAncestorOfType<AssistantPanel>() is not null;

    private static void Themed(Control control, AvaloniaProperty property, string key) => control.Bind(property, control.GetResourceObservable(key));

    private Button IconButton(string icon, string key, Action click)
    {
        var path = new Path { Width = 14, Height = 14 };
        path.Classes.Add("icon");
        path.Bind(Path.DataProperty, this.GetResourceObservable(icon));
        var button = new Button { Classes = { "ghost" }, Width = 28, Height = 28, MinHeight = 28, Padding = new Thickness(0), Content = path };
        ToolTip.SetTip(button, UiText.Get(key));
        AutomationProperties.SetName(button, UiText.Get(key));
        button.Click += (_, _) => click();
        return button;
    }

    private void Close()
    {
        if (_vm is not null)
            _vm.IsOpen = false;
    }

    private async void OnPromptKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) == 0)
            return;
        e.Handled = true;
        await PrepareAsync(AssistantAction.Generate);
    }

    private async Task PrepareAsync(AssistantAction action)
    {
        if (_vm is null)
            return;
        _vm.Action = action;
        _vm.Prompt = _prompt.Text ?? "";
        await _vm.PrepareAsync();
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AssistantViewModel.Prompt) && _vm?.Prompt.Length == 0)
            _prompt.Text = "";
        Refresh();
        if (e.PropertyName is nameof(AssistantViewModel.FixProposal) or nameof(AssistantViewModel.Diff))
            BuildConversation(scrollToEnd: false);
        if (e.PropertyName == nameof(AssistantViewModel.IsOpen) && _vm?.IsOpen == true)
            _prompt.Focus();
        if (e.PropertyName == nameof(AssistantViewModel.Preview) && _vm?.Preview is { } preview)
            _ = ShowPreviewAsync(preview);
    }

    private void OnEntriesChanged(object? sender, NotifyCollectionChangedEventArgs e) => BuildConversation(scrollToEnd: false);

    private async Task ShowPreviewAsync(AssistantPayloadPreview preview)
    {
        if (_previewOpen || _vm is not { } vm || TopLevel.GetTopLevel(this) is not Window owner)
            return;
        _previewOpen = true;
        try
        {
            if (await AssistantPreviewWindow.ShowAsync(owner, preview))
                await vm.SendAsync();
            else
                vm.CancelPreview();
        }
        finally
        {
            _previewOpen = false;
        }
    }

    private void Refresh()
    {
        var open = _vm?.IsOpen == true;
        IsVisible = open;
        if (_vm is null || !open)
            return;
        var ready = _vm.IsReady;
        _reason.Text = _vm.DisabledReason;
        _provider.Text = _vm.ProviderText;
        _provider.IsVisible = ready;
        _notReady.IsVisible = !ready;
        _scroll.IsVisible = _chips.IsVisible = _input.IsVisible = ready;
        _explain.IsVisible = ready;
        _fix.IsVisible = _vm.CanFix;
        _send.IsVisible = !_vm.IsBusy;
        _stop.IsVisible = _vm.IsBusy;
        _error.Text = _vm.Error;
        _error.IsVisible = ready && _vm.Error.Length > 0;
        _status.Text = _vm.StatusText;
        _status.IsVisible = ready && _vm.StatusText.Length > 0;
        var production = _vm.IsProduction;
        _schemaText.Text = production ? UiText.Get("assistant.chip.production") : _vm.ContextChipText;
        Themed(_schemaChip, BackgroundProperty, production ? "SquillEnvProdSoftBrush" : "SquillBgRaisedBrush");
        Themed(_schemaChip, BorderBrushProperty, production ? "SquillEnvProdBrush" : "SquillBorderBrush");
        Themed(_schemaText, TextBlock.ForegroundProperty, production ? "SquillEnvProdBrush" : "SquillFg2Brush");
        _sampleChip.IsVisible = _vm.CanIncludeSampleRows;
        _sampleCheck.IsVisible = _vm.IncludeSampleRows;
        Themed(_sampleChip, BackgroundProperty, _vm.IncludeSampleRows ? "SquillBgActiveBrush" : "SquillBgRaisedBrush");
    }

    private void SizeBubbles()
    {
        var max = Math.Max(120, _scroll.Bounds.Width * 0.85);
        foreach (var bubble in _bubbles)
            bubble.MaxWidth = max;
    }

    // Built in code from the entries, so the headless tests can read the controls.
    private void BuildConversation(bool scrollToEnd)
    {
        var atEnd = scrollToEnd || _scroll.Offset.Y >= _scroll.Extent.Height - _scroll.Viewport.Height - 24;
        _conversation.Children.Clear();
        _bubbles.Clear();
        if (_vm is not null)
        {
            foreach (var entry in _vm.Entries)
                _conversation.Children.Add(BuildEntry(entry));
        }

        SizeBubbles();
        if (atEnd)
            Dispatcher.UIThread.Post(_scroll.ScrollToEnd, DispatcherPriority.Background);
    }

    private Control BuildEntry(AssistantEntry entry)
    {
        Control element = entry.Kind switch
        {
            AssistantEntryKind.User => BuildUser(entry),
            AssistantEntryKind.System => BuildSystem(entry),
            _ => entry.IsPending ? BuildPending() : BuildReply(entry),
        };
        AutomationProperties.SetName(element, entry.IsPending ? UiText.Get("assistant.working") : entry.Text);
        return element;
    }

    private Border BuildUser(AssistantEntry entry)
    {
        var bubble = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Right,
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(10, 8),
            Child = Prose(entry.Text),
        };
        Themed(bubble, BackgroundProperty, "SquillBgRaisedBrush");
        _bubbles.Add(bubble);
        return bubble;
    }

    private static SelectableTextBlock BuildSystem(AssistantEntry entry)
    {
        var line = new SelectableTextBlock { Text = entry.Text, FontSize = 12, FontStyle = FontStyle.Italic, TextWrapping = TextWrapping.Wrap };
        Themed(line, TextBlock.ForegroundProperty, entry.IsError ? "SquillDangerBrush" : "SquillFg2Brush");
        return line;
    }

    // Avalonia has no progress ring: a short indeterminate bar says the same.
    private static ProgressBar BuildPending() => new() { IsIndeterminate = true, Width = 64, Height = 3, HorizontalAlignment = HorizontalAlignment.Left };

    private StackPanel BuildReply(AssistantEntry entry)
    {
        var reply = new StackPanel { Spacing = 8 };
        if (_vm is null)
            return reply;
        foreach (var block in entry.Blocks)
        {
            if (!block.IsSql)
                reply.Children.Add(Prose(block.Text));
            else if (block == _vm.FixProposal && _vm.Diff.Count > 0)
                reply.Children.Add(BuildProposal(block, _vm.Diff));
            else
                reply.Children.Add(BuildSql(block));
        }

        return reply;
    }

    private static SelectableTextBlock Prose(string text)
    {
        var prose = new SelectableTextBlock { Text = text, TextWrapping = TextWrapping.Wrap };
        Themed(prose, TextBlock.ForegroundProperty, "SquillFgBrush");
        return prose;
    }

    private static Button Ghost(string key, Action click)
    {
        var button = new Button { Classes = { "ghost" }, Content = UiText.Get(key), MinHeight = 0, Padding = new Thickness(8, 2) };
        button.Click += (_, _) => click();
        return button;
    }

    // The SQL in mono text, capped at 360 px and then scrolled.
    private static Border SqlBox(AssistantBlock block)
    {
        var sql = new SelectableTextBlock { Text = block.Text, TextWrapping = TextWrapping.Wrap };
        // The "mono" class only styles TextBlock itself, not SelectableTextBlock.
        Themed(sql, TextBlock.FontFamilyProperty, "SquillFontMono");
        Themed(sql, TextBlock.ForegroundProperty, "SquillFgBrush");
        var box = new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(10, 8),
            Child = new ScrollViewer { MaxHeight = 360, Content = sql },
        };
        Themed(box, BackgroundProperty, "SquillBgBaseBrush");
        Themed(box, BorderBrushProperty, "SquillBorderSubtleBrush");
        return box;
    }

    private StackPanel BuildSql(AssistantBlock block)
    {
        var label = new TextBlock { Text = "SQL", FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
        Themed(label, TextBlock.ForegroundProperty, "SquillFg2Brush");
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, Children = { Ghost("assistant.insert", () => _vm?.InsertAtCaret(block)), Ghost("assistant.replace", () => _vm?.ReplaceSelection(block)), Ghost("assistant.copy", () => _vm?.Copy(block)) } };
        var header = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(buttons, Dock.Right);
        header.Children.Add(buttons);
        header.Children.Add(label);
        return new StackPanel { Spacing = 4, Children = { header, SqlBox(block) } };
    }

    // The proposed fix: the SQL, the failed statement and the fix side by side (created per card, the second pane follows the first), and Apply fix.
    private Border BuildProposal(AssistantBlock block, IReadOnlyList<AlignedLine> diff)
    {
        var title = new TextBlock { Text = UiText.Get("assistant.proposedFix"), FontWeight = FontWeight.SemiBold };
        Themed(title, TextBlock.ForegroundProperty, "SquillFgBrush");
        var failedPane = new DdlPane(sourceSide: true) { Lines = diff };
        var fixedPane = new DdlPane(sourceSide: false) { Lines = diff };
        failedPane.Scrolled += (_, _) => fixedPane.Follow(failedPane.Offset);
        fixedPane.Scrolled += (_, _) => failedPane.Follow(fixedPane.Offset);
        Grid.SetColumn(fixedPane, 1);
        var panes = new Grid { ColumnSpacing = 8, Height = Math.Min(diff.Count, 12) * DdlPane.RowHeight, ColumnDefinitions = { new ColumnDefinition(), new ColumnDefinition() }, Children = { failedPane, fixedPane } };
        var apply = new Button { Classes = { "primary" }, Content = UiText.Get("assistant.apply"), HorizontalAlignment = HorizontalAlignment.Left };
        apply.Click += (_, _) => _vm?.Apply(block);
        var card = new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(10, 8),
            Child = new StackPanel { Spacing = 8, Children = { title, SqlBox(block), panes, apply } },
        };
        Themed(card, BackgroundProperty, "SquillBgRaisedBrush");
        Themed(card, BorderBrushProperty, "SquillAccentBrush");
        return card;
    }
}
