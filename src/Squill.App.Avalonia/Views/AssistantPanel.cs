using System.Collections.Specialized;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Path = Avalonia.Controls.Shapes.Path;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Squill.App.Avalonia.Controls;
using Squill.Platform.Assistant;
using Squill.Presentation.Assistant;
using Squill.Presentation.Localization;

namespace Squill.App.Avalonia.Views;

/// <summary>The AI assistant panel under the editor: prompt, the three actions, the reply as prose and SQL blocks with their buttons.</summary>
internal sealed class AssistantPanel : Border
{
    private readonly TextBox _prompt = new() { PlaceholderText = UiText.Get("assistant.promptHint"), MinHeight = 32 };
    private readonly Button _generate = new() { Classes = { "primary" }, Content = UiText.Get("assistant.generate") };
    private readonly Button _explain = new() { Content = UiText.Get("assistant.explain") };
    private readonly Button _fix = new() { Content = UiText.Get("assistant.fix") };
    private readonly Button _stop = new() { Content = UiText.Get("editor.stop"), IsVisible = false };
    private readonly Button _close = new() { Classes = { "ghost" }, Width = 28, Height = 28, MinHeight = 28, Padding = new Thickness(0) };
    private readonly ProgressBar _busy = new() { IsIndeterminate = true, Height = 2, IsVisible = false };
    private readonly TextBlock _reason = new() { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _settingsLink = new() { Classes = { "ghost" }, Content = UiText.Get("assistant.settingsLink") };
    private readonly StackPanel _reasonRow = new() { Orientation = Orientation.Horizontal, Spacing = 6, IsVisible = false };
    private readonly TextBlock _error = new() { TextWrapping = TextWrapping.Wrap, IsVisible = false };
    private readonly StackPanel _reply = new() { Spacing = 8 };
    private readonly CheckBox _sampleRows = new() { Content = UiText.Get("assistant.sampleRows"), IsVisible = false, VerticalAlignment = VerticalAlignment.Center };
    private readonly Grid _diff = new() { ColumnSpacing = 8, IsVisible = false };
    private DdlPane? _failedPane;
    private DdlPane? _fixedPane;
    private AssistantViewModel? _vm;
    private bool _previewOpen;

    /// <summary>Gets or sets what the <c>Settings...</c> link does; the main window opens the settings.</summary>
    public static Action? OpenSettings { get; set; }

    /// <summary>Creates the hidden panel.</summary>
    public AssistantPanel()
    {
        Padding = new Thickness(12, 8);
        BorderThickness = new Thickness(0, 1, 0, 0);
        IsVisible = false;
        this.Bind(BackgroundProperty, this.GetResourceObservable("SquillBgSurfaceBrush"));
        this.Bind(BorderBrushProperty, this.GetResourceObservable("SquillBorderBrush"));
        _reason.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("SquillFg2Brush"));
        _error.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("SquillDangerBrush"));
        var icon = new Path { Width = 12, Height = 12 };
        icon.Classes.Add("icon");
        icon.Bind(Path.DataProperty, this.GetResourceObservable("SquillIconClose"));
        _close.Content = icon;

        var title = new TextBlock { Text = UiText.Get("assistant.title"), FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        var header = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(_close, Dock.Right);
        header.Children.Add(_close);
        header.Children.Add(title);
        _reasonRow.Children.Add(_reason);
        _reasonRow.Children.Add(_settingsLink);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _sampleRows, _generate, _explain, _fix, _stop } };
        var promptRow = new Grid { ColumnSpacing = 8, ColumnDefinitions = { new ColumnDefinition(), new ColumnDefinition(GridLength.Auto) } };
        Grid.SetColumn(actions, 1);
        promptRow.Children.Add(_prompt);
        promptRow.Children.Add(actions);
        var scroll = new ScrollViewer { MaxHeight = 260, Content = _reply };
        Child = new StackPanel { Spacing = 8, Children = { header, _busy, _reasonRow, promptRow, _error, _diff, scroll } };
        ToolTip.SetTip(_sampleRows, UiText.Get("assistant.sampleRowsTip"));
        _sampleRows.IsCheckedChanged += (_, _) =>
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
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                await PrepareAsync(AssistantAction.Generate);
            }
        };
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
        _vm.Prompt = _prompt.Text ?? "";
        await _vm.PrepareAsync();
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        Refresh();
        if (e.PropertyName == nameof(AssistantViewModel.IsOpen) && _vm?.IsOpen == true)
            _prompt.Focus();
        if (e.PropertyName == nameof(AssistantViewModel.Preview) && _vm?.Preview is { } preview)
            _ = ShowPreviewAsync(preview);
    }

    private void OnBlocksChanged(object? sender, NotifyCollectionChangedEventArgs e) => BuildReply();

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
        var usable = _vm.DisabledReason.Length == 0;
        _reason.Text = _vm.DisabledReason;
        _reasonRow.IsVisible = !usable;
        _generate.IsEnabled = _explain.IsEnabled = _fix.IsEnabled = usable && !_vm.IsBusy;
        _prompt.IsEnabled = usable;
        _busy.IsVisible = _stop.IsVisible = _vm.IsBusy;
        _error.Text = _vm.Error;
        _error.IsVisible = _vm.Error.Length > 0;
        _sampleRows.IsVisible = _vm.CanIncludeSampleRows;
        _sampleRows.IsChecked = _vm.IncludeSampleRows;
        ShowDiff(_vm.Diff);
    }

    // The two panes are created the first time a diff exists, not per tab.
    private void ShowDiff(IReadOnlyList<Squill.Presentation.Compare.AlignedLine> diff)
    {
        _diff.Height = Math.Min(diff.Count, 12) * DdlPane.RowHeight;
        _diff.IsVisible = diff.Count > 0;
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

    private void BuildReply()
    {
        _reply.Children.Clear();
        if (_vm is not { } vm)
            return;
        var firstSql = true;
        foreach (var block in vm.Blocks)
        {
            if (!block.IsSql)
            {
                _reply.Children.Add(new TextBlock { Text = block.Text, TextWrapping = TextWrapping.Wrap });
                continue;
            }

            var sql = new SelectableTextBlock { Text = block.Text, TextWrapping = TextWrapping.Wrap };
            sql.Classes.Add("mono");
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            var insert = new Button { Content = UiText.Get("assistant.insert") };
            insert.Click += (_, _) => vm.InsertAtCaret(block);
            var replace = new Button { Content = UiText.Get("assistant.replace") };
            replace.Click += (_, _) => vm.ReplaceSelection(block);
            var copy = new Button { Content = UiText.Get("assistant.copy") };
            copy.Click += (_, _) => vm.Copy(block);
            buttons.Children.Add(insert);
            buttons.Children.Add(replace);
            buttons.Children.Add(copy);
            if (firstSql && vm.Action == AssistantAction.Fix)
            {
                var apply = new Button { Classes = { "primary" }, Content = UiText.Get("assistant.apply") };
                apply.Click += (_, _) => vm.Apply(block);
                buttons.Children.Add(apply);
            }

            firstSql = false;
            var box = new Border { BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 8), Child = new StackPanel { Spacing = 8, Children = { sql, buttons } } };
            box.Bind(BackgroundProperty, this.GetResourceObservable("SquillBgBaseBrush"));
            box.Bind(BorderBrushProperty, this.GetResourceObservable("SquillBorderSubtleBrush"));
            _reply.Children.Add(box);
        }
    }
}
