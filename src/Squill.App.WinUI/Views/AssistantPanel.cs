using System.Collections.Specialized;
using System.ComponentModel;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Squill.App.WinUI.Controls;
using Squill.Presentation.Assistant;
using Squill.Presentation.Localization;
using Windows.System;
using Windows.UI.Core;

namespace Squill.App.WinUI.Views;

/// <summary>The AI assistant panel docked on the right of a query tab: header, conversation, context chips, multi-line input and token line.</summary>
internal sealed partial class AssistantPanel : UserControl
{
    private readonly TextBox _prompt = new()
    {
        PlaceholderText = UiText.Get("assistant.promptHint"),
        AcceptsReturn = true,
        TextWrapping = TextWrapping.Wrap,
        MinHeight = 64,
        MaxHeight = 140,
    };

    private readonly Button _send = new() { Style = Res("PrimaryButtonStyle"), Content = UiText.Get("assistant.send"), VerticalAlignment = VerticalAlignment.Bottom };
    private readonly Button _stop = new() { Content = UiText.Get("editor.stop"), VerticalAlignment = VerticalAlignment.Bottom, Visibility = Visibility.Collapsed };
    private readonly Button _explain = new() { Style = Res("GhostButtonStyle"), Content = UiText.Get("assistant.explain"), Visibility = Visibility.Collapsed };
    private readonly Button _fix = new() { Style = Res("GhostButtonStyle"), Content = UiText.Get("assistant.fix"), Visibility = Visibility.Collapsed };
    private readonly Button _setUp = new() { Style = Res("PrimaryButtonStyle"), Content = UiText.Get("assistant.setUp"), HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBlock _title = new() { Text = UiText.Get("assistant.title"), FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _provider = new() { FontSize = 12, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _reason = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _error = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(12, 4, 12, 0), Visibility = Visibility.Collapsed };
    private readonly TextBlock _status = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(12, 0, 12, 8), Visibility = Visibility.Collapsed };
    private readonly TextBlock _schemaText = new() { FontSize = 12 };
    private readonly TextBlock _sampleText = new() { FontSize = 12, Text = UiText.Get("assistant.chip.sampleRows") };
    private readonly Border _schemaChip = new() { CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Padding = new Thickness(10, 2, 10, 2) };
    private readonly Button _sampleChip = new() { CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Padding = new Thickness(10, 2, 10, 2), MinHeight = 0, MinWidth = 0, Visibility = Visibility.Collapsed };
    private readonly StackPanel _conversation = new() { Spacing = 10, Margin = new Thickness(12, 8, 12, 8) };
    private readonly ScrollViewer _scroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private readonly StackPanel _notReady = new() { Spacing = 12, Padding = new Thickness(14, 16, 14, 16) };
    private readonly Grid _chips = new() { Margin = new Thickness(12, 4, 12, 4), ColumnSpacing = 6 };
    private readonly Grid _input = new() { Margin = new Thickness(12, 4, 12, 4), ColumnSpacing = 8 };
    private readonly Grid _diff = new() { ColumnSpacing = 8 };
    private readonly Border _header = new() { Height = 40, Padding = new Thickness(14, 0, 8, 0), BorderThickness = new Thickness(0, 0, 0, 1) };
    private readonly List<(Button Button, string Icon)> _iconButtons = [];
    private readonly List<Border> _bubbles = [];
    private readonly List<FrameworkElement> _sampleIcon = [];
    private DdlPane? _failedPane;
    private DdlPane? _fixedPane;
    private AssistantViewModel? _vm;
    private bool _previewOpen;
    private bool _pinToEnd;

    /// <summary>Gets or sets what the settings button and <c>Set up...</c> do; the main window opens the settings.</summary>
    public static Action? OpenSettings { get; set; }

    /// <summary>Creates the hidden panel.</summary>
    public AssistantPanel()
    {
        Visibility = Visibility.Collapsed;
        BorderThickness = new Thickness(1, 0, 0, 0);
        _scroll.Content = _conversation;
        _scroll.SizeChanged += (_, _) => SizeBubbles();
        // Wrapped text and the diff panes settle after the first layout pass: keep following the newest entry until the user scrolls.
        _conversation.SizeChanged += (_, _) =>
        {
            if (_pinToEnd)
                ScrollToEnd();
        };
        _scroll.PointerWheelChanged += (_, _) => _pinToEnd = false;
        _provider.Margin = new Thickness(8, 0, 0, 0);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        buttons.Children.Add(IconButton("SquillIconPlus", "assistant.newConversation", () => _vm?.Clear()));
        buttons.Children.Add(IconButton("SquillIconSettings", "assistant.settings", () => OpenSettings?.Invoke()));
        buttons.Children.Add(IconButton("SquillIconClose", "preview.close", Close));
        var title = new StackPanel { Orientation = Orientation.Horizontal, Children = { _title, _provider } };
        Grid.SetColumn(buttons, 1);
        _header.Child = new Grid { ColumnDefinitions = { new ColumnDefinition(), new ColumnDefinition { Width = GridLength.Auto } }, Children = { title, buttons } };
        _notReady.Children.Add(_reason);
        _notReady.Children.Add(_setUp);
        _schemaChip.Child = _schemaText;
        _sampleChip.Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { _sampleText } };
        ToolTipService.SetToolTip(_sampleChip, UiText.Get("assistant.sampleRowsTip"));
        _chips.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _chips.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _chips.ColumnDefinitions.Add(new ColumnDefinition());
        _chips.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _chips.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Place(_schemaChip, 0);
        Place(_sampleChip, 1);
        Place(_explain, 3);
        Place(_fix, 4);
        _input.ColumnDefinitions.Add(new ColumnDefinition());
        _input.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var sendHost = new Grid { Children = { _send, _stop } };
        Grid.SetColumn(sendHost, 1);
        _input.Children.Add(_prompt);
        _input.Children.Add(sendHost);
        AutomationProperties.SetName(_prompt, UiText.Get("assistant.input"));
        Content = BuildRoot();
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
        // PreviewKeyDown runs before the window-level Ctrl+Enter accelerators (run the query, test the connection).
        _prompt.PreviewKeyDown += async (_, e) =>
        {
            if (e.Key == VirtualKey.Enter && InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control).HasFlag(CoreVirtualKeyStates.Down))
            {
                e.Handled = true;
                await PrepareAsync(AssistantAction.Generate);
            }
        };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == VirtualKey.Escape)
            {
                e.Handled = true;
                Close();
            }
        };
        Paint();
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

    /// <summary>Paints the panel with the brushes of the theme it is shown in.</summary>
    public void Paint()
    {
        Background = Tokens.Brush(this, "SquillBgSurfaceBrush");
        BorderBrush = Tokens.Brush(this, "SquillBorderBrush");
        _header.BorderBrush = Tokens.Brush(this, "SquillBorderSubtleBrush");
        _title.Foreground = Tokens.Brush(this, "SquillFgBrush");
        _provider.Foreground = _reason.Foreground = _status.Foreground = Tokens.Brush(this, "SquillFg2Brush");
        _schemaText.Foreground = _sampleText.Foreground = Tokens.Brush(this, "SquillFg2Brush");
        _error.Foreground = Tokens.Brush(this, "SquillDangerBrush");
        _sampleChip.Background = Tokens.Brush(this, "SquillBgRaisedBrush");
        _sampleChip.BorderBrush = Tokens.Brush(this, "SquillBorderBrush");
        foreach (var (button, icon) in _iconButtons)
            button.Content = Icons.Create(icon, 14, Tokens.Brush(this, "SquillFg2Brush"));
        foreach (var icon in _sampleIcon)
            Icons.SetStroke(icon, Tokens.Brush(this, "SquillFgBrush"));
        Refresh();
        BuildConversation(scrollToEnd: false);
    }

    private static Style Res(string key) => (Style)Application.Current.Resources[key];

    private void Place(FrameworkElement element, int column)
    {
        Grid.SetColumn(element, column);
        _chips.Children.Add(element);
    }

    private Grid BuildRoot()
    {
        var root = new Grid();
        for (var i = 0; i < 6; i++)
            root.RowDefinitions.Add(new RowDefinition { Height = i == 1 ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
        Grid.SetRow(_notReady, 1);
        Grid.SetRow(_scroll, 1);
        Grid.SetRow(_chips, 2);
        Grid.SetRow(_error, 3);
        Grid.SetRow(_input, 4);
        Grid.SetRow(_status, 5);
        foreach (var part in new UIElement[] { _header, _notReady, _scroll, _chips, _error, _input, _status })
            root.Children.Add(part);
        return root;
    }

    private Button IconButton(string icon, string key, Action click)
    {
        var button = new Button { Style = Res("IconButtonStyle") };
        ToolTipService.SetToolTip(button, UiText.Get(key));
        AutomationProperties.SetName(button, UiText.Get(key));
        button.Click += (_, _) => click();
        _iconButtons.Add((button, icon));
        return button;
    }

    private void Close()
    {
        if (_vm is not null)
            _vm.IsOpen = false;
    }

    private async Task PrepareAsync(AssistantAction action)
    {
        if (_vm is null)
            return;
        _vm.Action = action;
        _vm.Prompt = _prompt.Text;
        await _vm.PrepareAsync();
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AssistantViewModel.Prompt) && _vm?.Prompt.Length == 0)
            _prompt.Text = "";
        Refresh();
        if (e.PropertyName is nameof(AssistantViewModel.FixProposal) or nameof(AssistantViewModel.IsProduction))
            BuildConversation(scrollToEnd: false);
        if (e.PropertyName == nameof(AssistantViewModel.IsOpen) && _vm?.IsOpen == true)
            _prompt.Focus(FocusState.Programmatic);
        if (e.PropertyName == nameof(AssistantViewModel.Preview) && _vm?.Preview is { } preview)
            _ = ShowPreviewAsync(preview);
    }

    private void OnEntriesChanged(object? sender, NotifyCollectionChangedEventArgs e) => BuildConversation(scrollToEnd: false);

    private async Task ShowPreviewAsync(Squill.Platform.Assistant.AssistantPayloadPreview preview)
    {
        if (_previewOpen || _vm is not { } vm || XamlRoot is null)
            return;
        _previewOpen = true;
        try
        {
            var send = await AssistantPreviewDialog.ShowAsync((FrameworkElement)XamlRoot.Content, preview);
            if (send)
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
        Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        if (_vm is null || !open)
            return;
        var ready = _vm.IsReady;
        _reason.Text = _vm.DisabledReason;
        _provider.Text = _vm.ProviderText;
        _provider.Visibility = ready ? Visibility.Visible : Visibility.Collapsed;
        _notReady.Visibility = ready ? Visibility.Collapsed : Visibility.Visible;
        _scroll.Visibility = _chips.Visibility = _input.Visibility = ready ? Visibility.Visible : Visibility.Collapsed;
        _explain.Visibility = ready ? Visibility.Visible : Visibility.Collapsed;
        _fix.Visibility = _vm.CanFix ? Visibility.Visible : Visibility.Collapsed;
        _send.Visibility = _vm.IsBusy ? Visibility.Collapsed : Visibility.Visible;
        _stop.Visibility = _vm.IsBusy ? Visibility.Visible : Visibility.Collapsed;
        _error.Text = _vm.Error;
        _error.Visibility = ready && _vm.Error.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        _status.Text = _vm.StatusText;
        _status.Visibility = ready && _vm.StatusText.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        _schemaText.Text = _vm.IsProduction ? UiText.Get("assistant.chip.production") : _vm.ContextChipText;
        _schemaChip.Background = Tokens.Brush(this, _vm.IsProduction ? "SquillEnvProdSoftBrush" : "SquillBgRaisedBrush");
        _schemaChip.BorderBrush = Tokens.Brush(this, _vm.IsProduction ? "SquillEnvProdBrush" : "SquillBorderBrush");
        _schemaText.Foreground = Tokens.Brush(this, _vm.IsProduction ? "SquillEnvProdBrush" : "SquillFg2Brush");
        _sampleChip.Visibility = _vm.CanIncludeSampleRows ? Visibility.Visible : Visibility.Collapsed;
        ShowSampleChip(_vm.IncludeSampleRows);
        ShowDiff(_vm.Diff);
    }

    // A check mark in front of the text while the next request carries sample rows.
    private void ShowSampleChip(bool on)
    {
        var panel = (StackPanel)_sampleChip.Content;
        if (on && _sampleIcon.Count == 0)
        {
            var icon = Icons.Create("SquillIconCheck", 12, Tokens.Brush(this, "SquillFgBrush"));
            _sampleIcon.Add(icon);
            panel.Children.Insert(0, icon);
        }
        else if (!on && _sampleIcon.Count > 0)
        {
            panel.Children.Remove(_sampleIcon[0]);
            _sampleIcon.Clear();
        }

        _sampleChip.Background = Tokens.Brush(this, on ? "SquillBgActiveBrush" : "SquillBgRaisedBrush");
    }

    // The two panes are created the first time a diff exists, not per tab.
    private void ShowDiff(IReadOnlyList<Squill.Presentation.Compare.AlignedLine> diff)
    {
        _diff.Height = Math.Min(diff.Count, 12) * 24; // DdlPane row height
        _diff.Visibility = diff.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (diff.Count == 0 || ReferenceEquals(_failedPane?.Lines, diff))
            return;
        if (_failedPane is null || _fixedPane is null)
        {
            _failedPane = new DdlPane(sourceSide: true);
            _fixedPane = new DdlPane(sourceSide: false);
            Grid.SetColumn(_fixedPane, 1);
            _diff.ColumnDefinitions.Add(new ColumnDefinition());
            _diff.ColumnDefinitions.Add(new ColumnDefinition());
            _diff.Children.Add(_failedPane);
            _diff.Children.Add(_fixedPane);
            _failedPane.Scrolled += (_, _) => _fixedPane.Follow(_failedPane.Offset);
            _fixedPane.Scrolled += (_, _) => _failedPane.Follow(_fixedPane.Offset);
        }

        _failedPane.Lines = diff;
        _fixedPane.Lines = diff;
    }

    private void SizeBubbles()
    {
        var max = Math.Max(120, _scroll.ActualWidth * 0.85);
        foreach (var bubble in _bubbles)
            bubble.MaxWidth = max;
    }

    // Built in code: a bound item list is not AOT-safe in this head.
    private void BuildConversation(bool scrollToEnd)
    {
        var offset = _scroll.VerticalOffset;
        var atEnd = scrollToEnd || offset >= _scroll.ScrollableHeight - 24;
        if (_diff.Parent is Panel owner)
            owner.Children.Remove(_diff);
        _conversation.Children.Clear();
        _bubbles.Clear();
        if (_vm is not null)
        {
            foreach (var entry in _vm.Entries)
                _conversation.Children.Add(BuildEntry(entry));
        }

        SizeBubbles();
        ShowDiff(_vm?.Diff ?? []);
        _scroll.UpdateLayout();
        _pinToEnd = atEnd;
        if (atEnd)
            ScrollToEnd();
        else
            _scroll.ChangeView(null, offset, null, true);
    }

    private void ScrollToEnd() => _scroll.ChangeView(null, Math.Max(0, _scroll.ExtentHeight - _scroll.ViewportHeight), null, true);

    private FrameworkElement BuildEntry(AssistantEntry entry)
    {
        FrameworkElement element = entry.Kind switch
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
            Background = Tokens.Brush(this, "SquillBgRaisedBrush"),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(10, 8, 10, 8),
            Child = Prose(entry.Text),
        };
        _bubbles.Add(bubble);
        return bubble;
    }

    private TextBlock BuildSystem(AssistantEntry entry) => new()
    {
        Text = entry.Text,
        FontSize = 12,
        FontStyle = Windows.UI.Text.FontStyle.Italic,
        TextWrapping = TextWrapping.Wrap,
        IsTextSelectionEnabled = true,
        Foreground = Tokens.Brush(this, entry.IsError ? "SquillDangerBrush" : "SquillFg2Brush"),
    };

    private static ProgressRing BuildPending() => new() { Width = 16, Height = 16, IsActive = true, HorizontalAlignment = HorizontalAlignment.Left };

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
                reply.Children.Add(BuildProposal(block));
            else
                reply.Children.Add(BuildSql(block));
        }

        return reply;
    }

    private TextBlock Prose(string text) => new()
    {
        Text = text,
        TextWrapping = TextWrapping.Wrap,
        IsTextSelectionEnabled = true,
        Foreground = Tokens.Brush(this, "SquillFgBrush"),
    };

    private static Button Ghost(string key, Action click)
    {
        var button = new Button { Style = Res("GhostButtonStyle"), Content = UiText.Get(key), MinHeight = 0, Padding = new Thickness(8, 2, 8, 2) };
        button.Click += (_, _) => click();
        return button;
    }

    // The SQL in mono text, capped at 360 px and then scrolled.
    private Border SqlBox(AssistantBlock block)
    {
        var sql = new TextBlock
        {
            Text = block.Text,
            FontFamily = (FontFamily)Application.Current.Resources["SquillFontMono"],
            IsTextSelectionEnabled = true,
            TextWrapping = TextWrapping.Wrap,
            Foreground = Tokens.Brush(this, "SquillFgBrush"),
        };
        return new Border
        {
            Background = Tokens.Brush(this, "SquillBgBaseBrush"),
            BorderBrush = Tokens.Brush(this, "SquillBorderSubtleBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(10, 8, 10, 8),
            Child = new ScrollViewer { MaxHeight = 360, Content = sql },
        };
    }

    private StackPanel BuildSql(AssistantBlock block)
    {
        var label = new TextBlock { Text = "SQL", FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Foreground = Tokens.Brush(this, "SquillFg2Brush") };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, Children = { Ghost("assistant.insert", () => _vm?.InsertAtCaret(block)), Ghost("assistant.replace", () => _vm?.ReplaceSelection(block)), Ghost("assistant.copy", () => _vm?.Copy(block)) } };
        Grid.SetColumn(buttons, 1);
        var header = new Grid { ColumnDefinitions = { new ColumnDefinition(), new ColumnDefinition { Width = GridLength.Auto } }, Children = { label, buttons } };
        return new StackPanel { Spacing = 4, Children = { header, SqlBox(block) } };
    }

    // The proposed fix: the SQL, the two linked diff panes (moved here, one instance) and the button that puts it in the editor.
    private Border BuildProposal(AssistantBlock block)
    {
        var apply = new Button { Style = Res("PrimaryButtonStyle"), Content = UiText.Get("assistant.apply"), HorizontalAlignment = HorizontalAlignment.Left };
        apply.Click += (_, _) => _vm?.Apply(block);
        var title = new TextBlock { Text = UiText.Get("assistant.proposedFix"), FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = Tokens.Brush(this, "SquillFgBrush") };
        return new Border
        {
            Background = Tokens.Brush(this, "SquillBgRaisedBrush"),
            BorderBrush = Tokens.Brush(this, "SquillAccentBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(10, 8, 10, 8),
            Child = new StackPanel { Spacing = 8, Children = { title, SqlBox(block), _diff, apply } },
        };
    }
}
