using System.ComponentModel;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Squill.App.WinUI.Controls;
using Squill.Presentation.Localization;
using Squill.Presentation.Results;

namespace Squill.App.WinUI.Views;

/// <summary>A <see cref="GeometryPreviewViewModel"/> as a pannable canvas with fit and zoom buttons, a one-line summary and the properties of the clicked item.</summary>
public sealed partial class GeometryViewer : UserControl
{
    private readonly GeometryCanvas _canvas = new() { MinHeight = 120 };
    private readonly Button _fit = Tool("geometry.fit", "Fit");
    private readonly Button _zoomIn = Tool("geometry.zoomIn", "+");
    private readonly Button _zoomOut = Tool("geometry.zoomOut", "-");
    private readonly TextBlock _info = new() { FontSize = 12, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _message = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(12, 4, 12, 4), Visibility = Visibility.Collapsed };
    // Plain text blocks in a stack panel, no items binding (AOT trap of P20-27).
    private readonly StackPanel _properties = new() { Spacing = 2 };
    private readonly ScrollViewer _propertiesScroll = new() { MaxHeight = 110, Visibility = Visibility.Collapsed, Padding = new Thickness(12, 4, 12, 4) };
    private GeometryPreviewViewModel? _model;

    /// <summary>Creates the empty viewer.</summary>
    public GeometryViewer()
    {
        var tools = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Margin = new Thickness(12, 0, 6, 6) };
        tools.Children.Add(_fit);
        tools.Children.Add(_zoomIn);
        tools.Children.Add(_zoomOut);
        tools.Children.Add(_info);
        _propertiesScroll.Content = _properties;
        var root = new Grid { RowDefinitions = { new RowDefinition { Height = GridLength.Auto }, new RowDefinition { Height = GridLength.Auto }, new RowDefinition(), new RowDefinition { Height = GridLength.Auto } } };
        Grid.SetRow(_message, 1);
        Grid.SetRow(_canvas, 2);
        Grid.SetRow(_propertiesScroll, 3);
        root.Children.Add(tools);
        root.Children.Add(_message);
        root.Children.Add(_canvas);
        root.Children.Add(_propertiesScroll);
        Content = root;
        AutomationProperties.SetName(_canvas, UiText.Get("geometry.canvas"));
        Paint();
        ActualThemeChanged += (_, _) => Paint();
        Loaded += (_, _) => Paint();
        _fit.Click += (_, _) => _model?.ResetViewCommand.Execute(null);
        _zoomIn.Click += (_, _) => _model?.ZoomInCommand.Execute(null);
        _zoomOut.Click += (_, _) => _model?.ZoomOutCommand.Execute(null);
    }

    private static Button Tool(string key, string content)
    {
        var button = new Button { Height = 26, MinHeight = 26, MinWidth = 28, Padding = new Thickness(8, 0, 8, 0), Content = content };
        AutomationProperties.SetName(button, UiText.Get(key));
        ToolTipService.SetToolTip(button, UiText.Get(key));
        return button;
    }

    private void Paint()
    {
        _info.Foreground = Tokens.Brush(this, "SquillFg3Brush");
        _message.Foreground = Tokens.Brush(this, "SquillFg3Brush");
    }

    /// <summary>Shows another set of shapes, or nothing when <see langword="null"/>.</summary>
    /// <param name="model">The shapes to draw.</param>
    public void Attach(GeometryPreviewViewModel? model)
    {
        _model?.PropertyChanged -= OnModelChanged;
        _model = model;
        model?.PropertyChanged += OnModelChanged;
        _canvas.Model = model;
        var ready = model is { Status: GeometryStatus.Ready };
        _fit.IsEnabled = _zoomIn.IsEnabled = _zoomOut.IsEnabled = ready;
        _info.Text = model is { Status: GeometryStatus.Ready } m ? UiText.Format("geometry.summary", m.Features.Count, m.VertexCount) : "";
        // The PostGIS tip only helps when nothing could be read.
        var message = model is null ? null : string.Join(' ', new[] { model.Message, model.Notice, model.Status == GeometryStatus.Invalid ? GeometryPreviewViewModel.PostgisHint : null }.Where(s => !string.IsNullOrEmpty(s)));
        _message.Text = message ?? "";
        _message.Visibility = string.IsNullOrEmpty(message) ? Visibility.Collapsed : Visibility.Visible;
        ShowProperties();
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(GeometryPreviewViewModel.SelectedFeature))
            ShowProperties();
    }

    private void ShowProperties()
    {
        _properties.Children.Clear();
        if (_model?.SelectedFeature is not { } feature)
        {
            _propertiesScroll.Visibility = Visibility.Collapsed;
            return;
        }

        _properties.Children.Add(new TextBlock { Text = UiText.Format("geometry.featureId", feature.Id), FontWeight = FontWeights.SemiBold, FontSize = 12 });
        foreach (var (key, value) in feature.Properties)
            _properties.Children.Add(new TextBlock { Text = key + ": " + value, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, IsTextSelectionEnabled = true });
        _propertiesScroll.Visibility = Visibility.Visible;
    }
}
