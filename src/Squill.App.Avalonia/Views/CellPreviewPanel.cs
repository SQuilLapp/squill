using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Input.Platform;
using Avalonia.Media;
using Avalonia.Threading;
using Squill.App.Avalonia.Editors;
using Squill.Presentation.Editing;
using Squill.Presentation.Localization;
using Squill.Presentation.Results;

namespace Squill.App.Avalonia.Views;

/// <summary>The pane beside the result grid that shows the full value of the selected cell, indented when it is JSON, and applies an edit to the cell.</summary>
public sealed class CellPreviewPanel : Border
{
    private readonly TextBlock _title = new() { FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _type = new() { FontSize = 12, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBox _text = new() { AcceptsReturn = true, AcceptsTab = true, TextWrapping = TextWrapping.NoWrap, BorderThickness = new Thickness(0), CornerRadius = new CornerRadius(0) };
    private readonly ToggleButton _wrap = new() { Classes = { "ghost" }, Height = 26, MinHeight = 26, Padding = new Thickness(10, 0), VerticalContentAlignment = VerticalAlignment.Center, Content = CellPreviewViewModel.WrapLabel };
    private readonly Grid _center = new();
    private JsonTextView? _json;
    private readonly BinaryViewer _binary = new() { IsVisible = false };
    private readonly JsonTreeList _tree = new() { IsVisible = false };
    private readonly ToggleButton _viewText = new() { Height = 26, MinHeight = 26, Padding = new Thickness(10, 0), VerticalContentAlignment = VerticalAlignment.Center, Content = new TextBlock { Text = UiText.Get("json.viewText") } };
    private readonly ToggleButton _viewTree = new() { Height = 26, MinHeight = 26, Padding = new Thickness(10, 0), VerticalContentAlignment = VerticalAlignment.Center, Content = new TextBlock { Text = UiText.Get("json.viewTree") } };
    private readonly GeometryViewer _map = new() { IsVisible = false };
    private readonly ToggleButton _viewMap = new() { Height = 26, MinHeight = 26, Padding = new Thickness(10, 0), VerticalContentAlignment = VerticalAlignment.Center, Content = new TextBlock { Text = UiText.Get("geometry.viewMap") }, IsVisible = false };
    private readonly Grid _views = new() { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,Auto,*"), Margin = new Thickness(12, 0, 6, 6), IsVisible = false };
    private readonly TextBlock _error = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(12, 4) };
    private readonly TextBlock _notice = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, MaxLines = 2, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(12, 4), IsVisible = false };
    private readonly Button _format = new() { Classes = { "ghost" }, Height = 26, MinHeight = 26, Content = UiText.Get("preview.format") };
    private readonly Button _apply = new() { Classes = { "primary" }, Height = 26, MinHeight = 26, Content = UiText.Get("preview.apply") };
    private readonly Button _close = new() { Classes = { "ghost" }, Height = 26, MinHeight = 26, Content = UiText.Get("preview.close") };
    private readonly ProgressBar _working = new() { IsIndeterminate = true, Height = 2, IsVisible = false };
    private CellPreviewViewModel? _model;
    private bool _syncing;
    private readonly GeometryMapState _mapState = new();

    /// <summary>Creates the hidden pane.</summary>
    public CellPreviewPanel()
    {
        IsVisible = false;
        BorderThickness = new Thickness(1, 0, 0, 0);
        this.Bind(BackgroundProperty, this.GetResourceObservable("SquillBgSurfaceBrush"));
        this.Bind(BorderBrushProperty, this.GetResourceObservable("SquillBorderSubtleBrush"));
        _title.Bind(TextBlock.ForegroundProperty, _title.GetResourceObservable("SquillFgBrush"));
        _type.Bind(TextBlock.ForegroundProperty, _type.GetResourceObservable("SquillFg3Brush"));
        _notice.Bind(TextBlock.ForegroundProperty, _notice.GetResourceObservable("SquillFg3Brush"));
        _error.Bind(TextBlock.ForegroundProperty, _error.GetResourceObservable("SquillDangerBrush"));
        _text.Bind(TemplatedControl.BackgroundProperty, _text.GetResourceObservable("SquillBgBaseBrush"));
        _text.Bind(TemplatedControl.ForegroundProperty, _text.GetResourceObservable("SquillFgBrush"));
        _text.Bind(TemplatedControl.FontFamilyProperty, _text.GetResourceObservable("SquillFontMono"));

        var header = new DockPanel { Margin = new Thickness(12, 6, 6, 6), LastChildFill = true };
        DockPanel.SetDock(_close, Dock.Right);
        header.Children.Add(_close);
        var names = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        names.Children.Add(_title);
        names.Children.Add(_type);
        header.Children.Add(names);

        // A WrapPanel so the longer French labels move to a second line instead of being clipped.
        var footer = new WrapPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(6) };
        _wrap.Margin = _format.Margin = new Thickness(0, 0, 6, 0);
        footer.Children.Add(_wrap);
        footer.Children.Add(_format);
        footer.Children.Add(_apply);

        var bottom = new StackPanel();
        bottom.Children.Add(_notice);
        bottom.Children.Add(_error);
        bottom.Children.Add(footer);

        _viewTree.Margin = new Thickness(4, 0);
        _viewMap.Margin = new Thickness(0, 0, 4, 0);
        Grid.SetColumn(_viewTree, 1);
        Grid.SetColumn(_tree.SearchBox, 3);
        _views.Children.Add(_viewText);
        _views.Children.Add(_viewTree);
        _views.Children.Add(_tree.SearchBox);
        Grid.SetColumn(_viewMap, 2);
        _views.Children.Add(_viewMap);
        _center.Children.Add(_text);
        _center.Children.Add(_tree);
        _center.Children.Add(_binary);
        _center.Children.Add(_map);

        var root = new DockPanel();
        AutomationProperties.SetName(_working, UiText.Get("preview.working"));
        DockPanel.SetDock(header, Dock.Top);
        DockPanel.SetDock(_working, Dock.Top);
        DockPanel.SetDock(_views, Dock.Top);
        DockPanel.SetDock(bottom, Dock.Bottom);
        root.Children.Add(header);
        root.Children.Add(_working);
        root.Children.Add(_views);
        root.Children.Add(bottom);
        root.Children.Add(_center);
        Child = root;

        _text.TextChanged += (_, _) =>
        {
            // The native box can raise TextChanged late: ignore the echo of the emptying done while the editor is shown.
            if (_model is not null && !_syncing && _json?.Control.IsVisible != true && _model.Text != (_text.Text ?? ""))
                _model.Text = _text.Text ?? "";
        };
        // While only the start of a long value is shown, copying all the shown text copies the whole value.
        _text.CopyingToClipboard += (_, e) =>
        {
            if (_model is { IsTruncated: true, FullValue: { } full } && _text.SelectionEnd - _text.SelectionStart == (_text.Text ?? "").Length
                && TopLevel.GetTopLevel(_text)?.Clipboard is { } clipboard)
            {
                e.Handled = true;
                _ = clipboard.SetTextAsync(full);
            }
        };
        // Replaces the built-in paste so a long text can show the busy popup before the insert blocks the UI thread.
        _text.PastingFromClipboard += (_, e) =>
        {
            e.Handled = true;
            _ = PasteAsync();
        };
        _wrap.Click += (_, _) =>
        {
            if (_model is not null)
                _model.WrapLines = _wrap.IsChecked == true;
        };
        _viewText.Click += (_, _) => SetMode(JsonViewMode.Text);
        _viewTree.Click += (_, _) => SetMode(JsonViewMode.Tree);
        _viewMap.Click += (_, _) => ToggleMap(_viewMap.IsChecked == true);
        _close.Click += (_, _) => _model?.CloseCommand.Execute(null);
        _format.Click += (_, _) => _model?.FormatCommand.Execute(null);
        _apply.Click += (_, _) => _model?.ApplyCommand.Execute(null);
    }

    /// <summary>Gets a value indicating whether the keyboard focus is in the JSON code editor, which then keeps <c>Ctrl+F</c> for its own find.</summary>
    public bool IsEditorFocused => _json?.Control.IsKeyboardFocusWithin == true;

    /// <summary>Raised when the pane is shown or hidden; the argument tells which.</summary>
    public event EventHandler<bool>? OpenChanged;

    /// <summary>Raised when a long paste into the pane starts (<see langword="true"/>) and ends (<see langword="false"/>).</summary>
    public event EventHandler<bool>? BusyChanged;

    private async Task PasteAsync()
    {
        string? text;
        try
        {
            text = TopLevel.GetTopLevel(_text)?.Clipboard is { } clipboard ? await clipboard.TryGetTextAsync() : null;
        }
        catch (Exception)
        {
            return;
        }

        if (text is null)
        {
            return;
        }

        if (!LongPaste.IsLong(text))
        {
            _text.SelectedText = text;
            return;
        }

        BusyChanged?.Invoke(this, true);
        try
        {
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Render);
            _text.SelectedText = text;
        }
        finally
        {
            BusyChanged?.Invoke(this, false);
        }
    }

    /// <summary>Shows the preview of another result, or nothing when <see langword="null"/>.</summary>
    /// <param name="model">The preview view-model of the result on screen.</param>
    public void Attach(CellPreviewViewModel? model)
    {
        _model?.ViewChanged -= OnModelChanged;
        _model = model;
        model?.ViewChanged += OnModelChanged;
        Sync();
    }

    private void SetMode(JsonViewMode mode)
    {
        _mapState.Hide();
        if (_model is not null)
            _model.ViewMode = mode;
        Sync();
    }

    // The shapes are read off the UI thread; a click on another cell while they load drops the late result.
    private void ToggleMap(bool on)
    {
        _mapState.Toggle(on, _map.Attach);
        Sync();
    }

    private void OnModelChanged(object? sender, EventArgs e) => Sync();

    // The big value goes to one control only: the editor when it is highlighted, else the native box.
    private void SyncText(CellPreviewViewModel m, bool highlighted)
    {
        if (highlighted)
        {
            if (_json is null)
            {
                _json = new JsonTextView();
                _center.Children.Add(_json.Control);
                _json.TextChanged += (_, _) =>
                {
                    if (_model is not null && !_syncing && _json.Control.IsVisible && _model.Text != _json.Text)
                        _model.Text = _json.Text;
                };
            }

            _text.Text = "";
            if (CellPreviewViewModel.NormalizeLineBreaks(_json.Text) != CellPreviewViewModel.NormalizeLineBreaks(m.Text))
                _json.SetText(m.Text);
            _json.IsReadOnly = !m.CanEdit;
            _json.WordWrap = m.WrapLines;
            _json.Control.IsVisible = true;
            return;
        }

        if (_json is { Control.IsVisible: true })
        {
            _json.SetText("");
            _json.Control.IsVisible = false;
        }

        if (CellPreviewViewModel.NormalizeLineBreaks(_text.Text ?? "") != CellPreviewViewModel.NormalizeLineBreaks(m.Text))
            _text.Text = m.Text;
        _text.IsReadOnly = !m.CanEdit || m.IsTruncated;
    }

    private void Sync()
    {
        var open = _model?.IsOpen == true;
        if (_model is { } m)
        {
            _syncing = true;
            try
            {
                _title.Text = m.Title;
                _type.Text = m.TypeText;
                var binary = m.IsBinary;
                var source = binary ? null : m.FullValue ?? m.Text;
                var canMap = !binary && GeometryParser.LooksLikeGeometry(source);
                var map = _mapState.Follow(source, canMap, _map.Attach);
                _viewMap.IsVisible = canMap;
                _viewMap.IsChecked = map;
                _map.IsVisible = map;
                _binary.Attach(m.Binary);
                _binary.IsVisible = binary;
                var notice = binary || map || m.IsTreeShown ? null : m.Notice ?? (m is { IsJson: true, Tree: { Status: JsonTreeStatus.TooLarge } big } ? big.Message : null);
                _notice.Text = notice;
                ToolTip.SetTip(_notice, notice);
                _notice.IsVisible = notice is not null;
                var hasTree = m.IsJson && m.Tree is { Status: JsonTreeStatus.Ready };
                _views.IsVisible = (hasTree || canMap) && !binary;
                _viewText.IsVisible = _viewTree.IsVisible = hasTree;
                var treeShown = m.IsTreeShown && !map;
                _viewTree.IsChecked = treeShown;
                _viewText.IsChecked = !treeShown && !map;
                SyncText(m, m.UseHighlightedText && !treeShown && !binary && !map);
                _tree.Attach(treeShown && !binary ? m.Tree : null);
                _tree.IsVisible = treeShown && !binary;
                _tree.SearchBox.IsVisible = _tree.IsVisible;
                _text.IsVisible = !treeShown && !binary && !map && _json is not { Control.IsVisible: true };
                _text.TextWrapping = m.WrapLines ? TextWrapping.Wrap : TextWrapping.NoWrap;
                _wrap.IsVisible = m.ShowWrap && !treeShown && !map;
                _wrap.IsChecked = m.WrapLines;
                _error.Text = m.Error;
                _error.IsVisible = m.HasError;
                _format.IsVisible = m.ShowFormat && !treeShown && !binary && !map;
                _format.Content = m.FormatLabel;
                _format.IsEnabled = m.CanFormat;
                _apply.IsVisible = m.ShowApply && !treeShown && !binary && !map;
                _apply.IsEnabled = m.ApplyCommand.CanExecute(null);
                _working.IsVisible = m.IsWorking;
            }
            finally
            {
                _syncing = false;
            }
        }

        if (!open)
            _json?.SetText("");

        if (IsVisible != open)
        {
            IsVisible = open;
            OpenChanged?.Invoke(this, open);
        }
    }
}
