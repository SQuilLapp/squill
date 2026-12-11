using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Squill.Presentation.Localization;
using Squill.Presentation.Results;

namespace Squill.App.Avalonia.Views;

/// <summary>A binary cell as a virtualized hex dump and, for a picture, an image fitted to the pane or at 1:1, with the file commands.</summary>
public sealed class BinaryViewer : Border
{
    private readonly ToggleButton _viewHex = Toggle("binary.viewHex");
    private readonly ToggleButton _viewImage = Toggle("binary.viewImage");
    private readonly ToggleButton _actual = Toggle("binary.actualSize");
    private readonly TextBlock _info = new() { FontSize = 12, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly ListBox _hex = new() { SelectionMode = SelectionMode.Single, BorderThickness = new Thickness(0) };
    private readonly Image _image = new() { Stretch = Stretch.Uniform };
    private readonly ScrollViewer _imageScroll = new() { IsVisible = false };
    private readonly Button _previous = SmallButton("<");
    private readonly Button _next = SmallButton(">");
    private readonly TextBlock _page = new() { FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _save = SmallButton(UiText.Get("binary.save"));
    private readonly Button _load = SmallButton(UiText.Get("binary.load"));
    private readonly TextBlock _error = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(12, 4), IsVisible = false };
    private readonly StackPanel _pager = new() { Orientation = Orientation.Horizontal, Spacing = 4, Margin = new Thickness(8, 0, 4, 6) };
    private BinaryPreviewViewModel? _model;
    private IReadOnlyList<HexRow>? _shownRows;
    private IImage? _bitmap; // typed as IImage: the viewer is a control and is never disposed itself
    private bool _showImage;
    private string? _imageError;

    /// <summary>Creates the empty viewer.</summary>
    public BinaryViewer()
    {
        this.Bind(BackgroundProperty, this.GetResourceObservable("SquillBgBaseBrush"));
        _hex.Bind(TemplatedControl.BackgroundProperty, _hex.GetResourceObservable("SquillBgBaseBrush"));
        _imageScroll.Bind(BackgroundProperty, _imageScroll.GetResourceObservable("SquillBgBaseBrush"));
        _info.Bind(TextBlock.ForegroundProperty, _info.GetResourceObservable("SquillFg3Brush"));
        _page.Bind(TextBlock.ForegroundProperty, _page.GetResourceObservable("SquillFg3Brush"));
        _error.Bind(TextBlock.ForegroundProperty, _error.GetResourceObservable("SquillDangerBrush"));

        var tools = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Margin = new Thickness(12, 0, 6, 6) };
        tools.Children.Add(_viewHex);
        tools.Children.Add(_viewImage);
        tools.Children.Add(_actual);
        tools.Children.Add(_info);
        _pager.Children.Add(_previous);
        _pager.Children.Add(_next);
        _pager.Children.Add(_page);
        _pager.Children.Add(_save);
        _pager.Children.Add(_load);
        _imageScroll.Content = _image;

        _hex.ItemTemplate = new FuncDataTemplate<HexRow>((row, _) =>
        {
            if (row is null)
                return null;
            var line = new TextBlock { FontSize = 12, Text = $"{row.Offset}  {row.Hex,-47}  {row.Ascii}" };
            line.Bind(TextBlock.FontFamilyProperty, line.GetResourceObservable("SquillFontMono"));
            line.Bind(TextBlock.ForegroundProperty, line.GetResourceObservable("SquillFgBrush"));
            return line;
        });
        _hex.ContainerPrepared += (_, e) =>
        {
            if (e.Container is ListBoxItem item)
                item.Padding = new Thickness(12, 0);
        };

        var bottom = new StackPanel();
        bottom.Children.Add(_error);
        bottom.Children.Add(_pager);
        var dock = new DockPanel();
        DockPanel.SetDock(tools, Dock.Top);
        DockPanel.SetDock(bottom, Dock.Bottom);
        var center = new Grid();
        center.Children.Add(_hex);
        center.Children.Add(_imageScroll);
        dock.Children.Add(tools);
        dock.Children.Add(bottom);
        dock.Children.Add(center);
        Child = dock;
        AutomationProperties.SetName(_hex, UiText.Get("binary.viewHex"));
        AutomationProperties.SetName(_image, UiText.Get("binary.viewImage"));
        ApplyZoom();

        _viewHex.Click += (_, _) => SetImage(false);
        _viewImage.Click += (_, _) => SetImage(true);
        _actual.Click += (_, _) => ApplyZoom();
        _previous.Click += (_, _) => _model?.PreviousPageCommand.Execute(null);
        _next.Click += (_, _) => _model?.NextPageCommand.Execute(null);
        _save.Click += (_, _) => _model?.SaveToFileCommand.Execute(null);
        _load.Click += (_, _) => _model?.LoadFromFileCommand.Execute(null);
    }

    private static ToggleButton Toggle(string key) => new() { Height = 26, MinHeight = 26, Padding = new Thickness(10, 0), VerticalContentAlignment = VerticalAlignment.Center, Content = new TextBlock { Text = UiText.Get(key) } };

    private static Button SmallButton(string text) => new() { Height = 26, MinHeight = 26, MinWidth = 28, Padding = new Thickness(8, 0), Content = text };

    /// <summary>Shows a binary value, or nothing when <see langword="null"/>.</summary>
    /// <param name="model">The binary preview of the cell; it stays owned by the caller.</param>
    public void Attach(BinaryPreviewViewModel? model)
    {
        if (ReferenceEquals(model, _model))
            return;
        _model?.PropertyChanged -= OnModelChanged;
        _model = model;
        model?.PropertyChanged += OnModelChanged;
        _imageError = null;
        _shownRows = null;
        _actual.IsChecked = false;
        ApplyZoom();
        _image.Source = null;
        (_bitmap as IDisposable)?.Dispose();
        _bitmap = null;
        _showImage = model is { IsImage: true };
        if (_showImage)
            LoadImage();
        Sync();
    }

    private void OnModelChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => Sync();

    private void SetImage(bool show)
    {
        _showImage = show && _model is { IsImage: true } && _imageError is null;
        if (_showImage && _bitmap is null)
            LoadImage();
        Sync();
    }

    // Fit to the pane, or the pixels as they are with scroll bars.
    private void ApplyZoom()
    {
        var actual = _actual.IsChecked == true;
        _image.Stretch = actual ? Stretch.None : Stretch.Uniform;
        var bars = actual ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
        _imageScroll.HorizontalScrollBarVisibility = bars;
        _imageScroll.VerticalScrollBarVisibility = bars;
    }

    private void LoadImage()
    {
        if (_model?.ImageBytes is not { } bytes)
            return;
        try
        {
            using var stream = new MemoryStream(bytes, writable: false);
            _bitmap = new Bitmap(stream);
            _image.Source = _bitmap;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // A header that lied, or a format this build cannot decode (WebP): say so and fall back to the hex dump.
            _imageError = UiText.Format("binary.imageFailed", ex.Message);
            _showImage = false;
        }
    }

    private void Sync()
    {
        if (_model is not { } m)
            return;
        if (!ReferenceEquals(_shownRows, m.HexRows))
        {
            _shownRows = m.HexRows;
            _hex.ItemsSource = m.HexRows;
        }

        var image = _showImage;
        var size = m.Size.ToString("N0", CultureInfo.CurrentCulture);
        _viewImage.IsVisible = m.IsImage && _imageError is null;
        _viewHex.IsChecked = !image;
        _viewImage.IsChecked = image;
        _actual.IsVisible = image;
        _hex.IsVisible = !image;
        _imageScroll.IsVisible = image;
        _previous.IsVisible = _next.IsVisible = _page.IsVisible = !image;
        _previous.IsEnabled = m.PreviousPageCommand.CanExecute(null);
        _next.IsEnabled = m.NextPageCommand.CanExecute(null);
        _page.Text = UiText.Format("binary.page", m.PageIndex + 1, m.PageCount);
        _info.Text = image
            ? UiText.Format("binary.imageInfo", m.ImageWidth, m.ImageHeight, size)
            : UiText.Format("binary.hexInfo", size);
        _load.IsVisible = m.CanLoad;
        var error = m.Error ?? _imageError;
        _error.Text = error;
        _error.IsVisible = error is not null;
    }
}
