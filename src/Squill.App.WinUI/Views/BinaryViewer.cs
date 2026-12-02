using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Squill.Presentation.Localization;
using Squill.Presentation.Results;
using Windows.Storage.Streams;

namespace Squill.App.WinUI.Views;

/// <summary>A binary cell as a virtualized hex dump and, for a picture, an image fitted to the pane or at 1:1, with the file commands.</summary>
public sealed partial class BinaryViewer : UserControl
{
    private readonly ToggleButton _viewHex = Toggle("binary.viewHex");
    private readonly ToggleButton _viewImage = Toggle("binary.viewImage");
    private readonly ToggleButton _actual = Toggle("binary.actualSize");
    private readonly TextBlock _info = new() { FontSize = 12, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    // The rows are elements, not model objects: a ListView over plain objects needs a template, which the AOT build cannot load.
    private readonly ListView _hex = new() { SelectionMode = ListViewSelectionMode.None, IsItemClickEnabled = false };
    private readonly Image _image = new() { Stretch = Stretch.Uniform };
    private readonly ScrollViewer _imageScroll = new() { Visibility = Visibility.Collapsed };
    private readonly Button _previous = new() { Height = 26, MinHeight = 26, MinWidth = 28, Padding = new Thickness(6, 0, 6, 0), Content = "<" };
    private readonly Button _next = new() { Height = 26, MinHeight = 26, MinWidth = 28, Padding = new Thickness(6, 0, 6, 0), Content = ">" };
    private readonly TextBlock _page = new() { FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _save = new() { Height = 26, MinHeight = 26, Padding = new Thickness(8, 0, 8, 0), Content = UiText.Get("binary.save") };
    private readonly Button _load = new() { Height = 26, MinHeight = 26, Padding = new Thickness(8, 0, 8, 0), Content = UiText.Get("binary.load") };
    private readonly TextBlock _error = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(12, 4, 12, 4), Visibility = Visibility.Collapsed };
    private readonly StackPanel _pager = new() { Orientation = Orientation.Horizontal, Spacing = 4, Margin = new Thickness(8, 0, 4, 6) };
    private BinaryPreviewViewModel? _model;
    private IReadOnlyList<HexRow>? _shownRows;
    private bool _showImage;
    private string? _imageError;
    private int _imageRequest;

    /// <summary>Creates the empty viewer.</summary>
    public BinaryViewer()
    {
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

        var root = new Grid { RowDefinitions = { new RowDefinition { Height = GridLength.Auto }, new RowDefinition(), new RowDefinition { Height = GridLength.Auto }, new RowDefinition { Height = GridLength.Auto } } };
        Grid.SetRow(_hex, 1);
        Grid.SetRow(_imageScroll, 1);
        Grid.SetRow(_error, 2);
        Grid.SetRow(_pager, 3);
        root.Children.Add(tools);
        root.Children.Add(_hex);
        root.Children.Add(_imageScroll);
        root.Children.Add(_error);
        root.Children.Add(_pager);
        Content = root;
        AutomationProperties.SetName(_hex, UiText.Get("binary.viewHex"));
        AutomationProperties.SetName(_image, UiText.Get("binary.viewImage"));
        Paint();
        ActualThemeChanged += (_, _) =>
        {
            Paint();
            _shownRows = null;
            Sync();
        };

        _viewHex.Click += (_, _) => SetImage(false);
        _viewImage.Click += (_, _) => SetImage(true);
        _actual.Click += (_, _) => ApplyZoom();
        _previous.Click += (_, _) => _model?.PreviousPageCommand.Execute(null);
        _next.Click += (_, _) => _model?.NextPageCommand.Execute(null);
        _save.Click += (_, _) => _model?.SaveToFileCommand.Execute(null);
        _load.Click += (_, _) => _model?.LoadFromFileCommand.Execute(null);
    }

    private static ToggleButton Toggle(string key) => new() { Height = 26, MinHeight = 26, Padding = new Thickness(10, 0, 10, 0), VerticalContentAlignment = VerticalAlignment.Center, Content = UiText.Get(key) };

    private void Paint()
    {
        _hex.Background = Tokens.Brush(this, "SquillBgBaseBrush");
        _imageScroll.Background = Tokens.Brush(this, "SquillBgBaseBrush");
        _info.Foreground = Tokens.Brush(this, "SquillFg3Brush");
        _page.Foreground = Tokens.Brush(this, "SquillFg3Brush");
        _error.Foreground = Tokens.Brush(this, "SquillDangerBrush");
    }

    /// <summary>Shows a binary value, or nothing when <see langword="null"/>.</summary>
    /// <param name="model">The binary preview of the cell; it stays owned by the caller.</param>
    public void Attach(BinaryPreviewViewModel? model)
    {
        if (ReferenceEquals(model, _model))
            return;
        _model?.PropertyChanged -= OnModelChanged;
        _model = model;
        model?.PropertyChanged += OnModelChanged;
        _imageRequest++;
        _imageError = null;
        _image.Source = null;
        _shownRows = null;
        _actual.IsChecked = false;
        ApplyZoom();
        _showImage = model is { IsImage: true };
        Sync();
        if (_showImage)
            _ = LoadImageAsync();
    }

    private void OnModelChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => Sync();

    private void SetImage(bool show)
    {
        _showImage = show && _model is { IsImage: true } && _imageError is null;
        Sync();
        if (_showImage && _image.Source is null)
            _ = LoadImageAsync();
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

    private async Task LoadImageAsync()
    {
        if (_model?.ImageBytes is not { } bytes)
            return;
        var request = ++_imageRequest;
        try
        {
            using var stream = new InMemoryRandomAccessStream();
            using (var writer = new DataWriter(stream.GetOutputStreamAt(0)))
            {
                writer.WriteBytes(bytes);
                await writer.StoreAsync();
                writer.DetachStream();
            }

            stream.Seek(0);
            var bitmap = new BitmapImage();
            await bitmap.SetSourceAsync(stream);
            if (request == _imageRequest)
                _image.Source = bitmap;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (request != _imageRequest)
                return;
            // A header that lied: say so and fall back to the hex dump.
            _imageError = UiText.Format("binary.imageFailed", ex.Message);
            _showImage = false;
            Sync();
        }
    }

    private void Sync()
    {
        if (_model is not { } m)
            return;
        if (!ReferenceEquals(_shownRows, m.HexRows))
        {
            _shownRows = m.HexRows;
            var mono = (FontFamily)Application.Current.Resources["SquillFontMono"];
            var brush = Tokens.Brush(this, "SquillFgBrush");
            var rows = new List<TextBlock>(m.HexRows.Count);
            foreach (var row in m.HexRows)
                rows.Add(new TextBlock { FontFamily = mono, FontSize = 12, Foreground = brush, Text = $"{row.Offset}  {row.Hex,-47}  {row.Ascii}" });
            _hex.ItemsSource = rows;
        }

        var image = _showImage;
        var size = m.Size.ToString("N0", CultureInfo.CurrentCulture);
        _viewImage.Visibility = m.IsImage && _imageError is null ? Visibility.Visible : Visibility.Collapsed;
        _viewHex.IsChecked = !image;
        _viewImage.IsChecked = image;
        _actual.Visibility = image ? Visibility.Visible : Visibility.Collapsed;
        _hex.Visibility = image ? Visibility.Collapsed : Visibility.Visible;
        _imageScroll.Visibility = image ? Visibility.Visible : Visibility.Collapsed;
        var paging = image ? Visibility.Collapsed : Visibility.Visible;
        _previous.Visibility = _next.Visibility = _page.Visibility = paging;
        _previous.IsEnabled = m.PreviousPageCommand.CanExecute(null);
        _next.IsEnabled = m.NextPageCommand.CanExecute(null);
        _page.Text = UiText.Format("binary.page", m.PageIndex + 1, m.PageCount);
        _info.Text = image
            ? UiText.Format("binary.imageInfo", m.ImageWidth, m.ImageHeight, size)
            : UiText.Format("binary.hexInfo", size);
        _load.Visibility = m.CanLoad ? Visibility.Visible : Visibility.Collapsed;
        var error = m.Error ?? _imageError;
        _error.Text = error ?? "";
        _error.Visibility = error is null ? Visibility.Collapsed : Visibility.Visible;
    }
}
