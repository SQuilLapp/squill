using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Squill.App.WinUI.Controls;
using Squill.Presentation.Assistant;
using Squill.Presentation.Localization;
using Windows.System;

namespace Squill.App.WinUI.Views;

/// <summary>The AI assistant panel under the editor: prompt, the three actions, the reply as prose and SQL blocks with their buttons.</summary>
internal sealed partial class AssistantPanel : UserControl
{
    private readonly TextBox _prompt = new() { PlaceholderText = UiText.Get("assistant.promptHint"), MinHeight = 32 };
    private readonly Button _generate = new() { Style = (Style)Application.Current.Resources["PrimaryButtonStyle"], Content = UiText.Get("assistant.generate") };
    private readonly Button _explain = new() { Content = UiText.Get("assistant.explain") };
    private readonly Button _fix = new() { Content = UiText.Get("assistant.fix") };
    private readonly Button _close = new() { Style = (Style)Application.Current.Resources["IconButtonStyle"] };
    private readonly Button _stop = new() { Content = UiText.Get("editor.stop"), Visibility = Visibility.Collapsed };
    private readonly ProgressRing _busy = new() { Width = 16, Height = 16, IsActive = false, Visibility = Visibility.Collapsed };
    private readonly TextBlock _title = new() { Text = UiText.Get("assistant.title"), FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _reason = new() { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    private readonly HyperlinkButton _settingsLink = new() { Content = UiText.Get("assistant.settingsLink"), Padding = new Thickness(4, 0, 4, 0) };
    private readonly StackPanel _reasonRow = new() { Orientation = Orientation.Horizontal, Spacing = 6, Visibility = Visibility.Collapsed };
    private readonly TextBlock _error = new() { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
    private readonly StackPanel _reply = new() { Spacing = 8 };
    private readonly CheckBox _sampleRows = new() { Content = UiText.Get("assistant.sampleRows"), Visibility = Visibility.Collapsed };
    private readonly Grid _diff = new() { ColumnSpacing = 8, Visibility = Visibility.Collapsed };
    private readonly ScrollViewer _replyScroll;
    private DdlPane? _failedPane;
    private DdlPane? _fixedPane;
    private AssistantViewModel? _vm;
    private bool _previewOpen;

    /// <summary>Gets or sets what the <c>Settings...</c> link does; the main window opens the settings.</summary>
    public static Action? OpenSettings { get; set; }

    /// <summary>Creates the hidden panel.</summary>
    public AssistantPanel()
    {
        Padding = new Thickness(12, 8, 12, 8);
        BorderThickness = new Thickness(0, 1, 0, 0);
        Visibility = Visibility.Collapsed;
        _close.Content = Icons.Create("SquillIconClose", 12, Tokens.Brush(this, "SquillFg2Brush"));
        _replyScroll = new ScrollViewer { MaxHeight = 260, Content = _reply, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var header = new Grid { ColumnSpacing = 8, ColumnDefinitions = { new ColumnDefinition { Width = GridLength.Auto }, new ColumnDefinition(), new ColumnDefinition { Width = GridLength.Auto }, new ColumnDefinition { Width = GridLength.Auto } } };
        Grid.SetColumn(_busy, 2);
        Grid.SetColumn(_close, 3);
        header.Children.Add(_title);
        header.Children.Add(_busy);
        header.Children.Add(_close);
        _reasonRow.Children.Add(_reason);
        _reasonRow.Children.Add(_settingsLink);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _sampleRows, _generate, _explain, _fix, _stop } };
        var promptRow = new Grid { ColumnSpacing = 8, ColumnDefinitions = { new ColumnDefinition(), new ColumnDefinition { Width = GridLength.Auto } } };
        Grid.SetColumn(actions, 1);
        promptRow.Children.Add(_prompt);
        promptRow.Children.Add(actions);
        Content = new StackPanel { Spacing = 8, Children = { header, _reasonRow, promptRow, _error, _diff, _replyScroll } };
        ToolTipService.SetToolTip(_sampleRows, UiText.Get("assistant.sampleRowsTip"));
        _sampleRows.Click += (_, _) =>
        {
            if (_vm is not null)
                _vm.IncludeSampleRows = _sampleRows.IsChecked == true;
        };
        _generate.Click += async (_, _) => await PrepareAsync(AssistantAction.Generate);
        _explain.Click += async (_, _) => await PrepareAsync(AssistantAction.Explain);
        _fix.Click += async (_, _) => await PrepareAsync(AssistantAction.Fix);
        _stop.Click += (_, _) => _vm?.Cancel();
        _close.Click += (_, _) => Close();
        _settingsLink.Click += (_, _) => OpenSettings?.Invoke();
        // Enter in the prompt only builds the preview; nothing is sent without the Send button of the dialog.
        _prompt.KeyDown += async (_, e) =>
        {
            if (e.Key == VirtualKey.Enter)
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
            _vm.Blocks.CollectionChanged -= OnBlocksChanged;
        }

        _vm = vm;
        if (vm is not null)
        {
            vm.PropertyChanged += OnChanged;
            vm.Blocks.CollectionChanged += OnBlocksChanged;
            _ = vm.RefreshAsync();
        }

        Refresh();
    }

    /// <summary>Paints the panel with the brushes of the theme it is shown in.</summary>
    public void Paint()
    {
        Background = Tokens.Brush(this, "SquillBgSurfaceBrush");
        BorderBrush = Tokens.Brush(this, "SquillBorderBrush");
        _close.Content = Icons.Create("SquillIconClose", 12, Tokens.Brush(this, "SquillFg2Brush"));
        _reason.Foreground = Tokens.Brush(this, "SquillFg2Brush");
        _error.Foreground = Tokens.Brush(this, "SquillDangerBrush");
        BuildReply();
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
        Refresh();
        if (e.PropertyName == nameof(AssistantViewModel.IsOpen) && _vm?.IsOpen == true)
            _prompt.Focus(FocusState.Programmatic);
        if (e.PropertyName == nameof(AssistantViewModel.Preview) && _vm?.Preview is { } preview)
            _ = ShowPreviewAsync(preview);
    }

    private void OnBlocksChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e) => BuildReply();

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
        var usable = _vm.DisabledReason.Length == 0;
        _reason.Text = _vm.DisabledReason;
        _reasonRow.Visibility = usable ? Visibility.Collapsed : Visibility.Visible;
        _generate.IsEnabled = _explain.IsEnabled = _fix.IsEnabled = usable && !_vm.IsBusy;
        _prompt.IsEnabled = usable;
        _busy.IsActive = _vm.IsBusy;
        _busy.Visibility = _vm.IsBusy ? Visibility.Visible : Visibility.Collapsed;
        _stop.Visibility = _vm.IsBusy ? Visibility.Visible : Visibility.Collapsed;
        _error.Text = _vm.Error;
        _error.Visibility = _vm.Error.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        _sampleRows.Visibility = _vm.CanIncludeSampleRows ? Visibility.Visible : Visibility.Collapsed;
        _sampleRows.IsChecked = _vm.IncludeSampleRows;
        ShowDiff(_vm.Diff);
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

    // Built in code: a bound item list is not AOT-safe in this head.
    private void BuildReply()
    {
        _reply.Children.Clear();
        if (_vm is null)
            return;
        var mono = (Microsoft.UI.Xaml.Media.FontFamily)Application.Current.Resources["SquillFontMono"];
        var firstSql = true;
        foreach (var block in _vm.Blocks)
        {
            if (!block.IsSql)
            {
                var prose = new TextBlock { Text = block.Text, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
                prose.Foreground = Tokens.Brush(this, "SquillFgBrush");
                _reply.Children.Add(prose);
                continue;
            }

            var box = new Border
            {
                Background = Tokens.Brush(this, "SquillBgBaseBrush"),
                BorderBrush = Tokens.Brush(this, "SquillBorderSubtleBrush"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(10, 8, 10, 8),
            };
            var sql = new TextBlock { Text = block.Text, FontFamily = mono, IsTextSelectionEnabled = true, TextWrapping = TextWrapping.Wrap };
            sql.Foreground = Tokens.Brush(this, "SquillFgBrush");
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            var insert = new Button { Content = UiText.Get("assistant.insert") };
            insert.Click += (_, _) => _vm.InsertAtCaret(block);
            var replace = new Button { Content = UiText.Get("assistant.replace") };
            replace.Click += (_, _) => _vm.ReplaceSelection(block);
            var copy = new Button { Content = UiText.Get("assistant.copy") };
            copy.Click += (_, _) => _vm.Copy(block);
            buttons.Children.Add(insert);
            buttons.Children.Add(replace);
            buttons.Children.Add(copy);
            if (firstSql && _vm.Action == AssistantAction.Fix)
            {
                var apply = new Button { Style = (Style)Application.Current.Resources["PrimaryButtonStyle"], Content = UiText.Get("assistant.apply") };
                apply.Click += (_, _) => _vm.Apply(block);
                buttons.Children.Add(apply);
            }

            firstSql = false;
            box.Child = new StackPanel { Spacing = 8, Children = { sql, buttons } };
            _reply.Children.Add(box);
        }
    }
}
