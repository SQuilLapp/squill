using System.ComponentModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Squill.App.Avalonia.Controls;
using Squill.Presentation.Localization;
using Squill.Presentation.Results;

namespace Squill.App.Avalonia.Views;

/// <summary>A <see cref="GeometryPreviewViewModel"/> as a pannable canvas with fit and zoom buttons, a one-line summary and the properties of the clicked item.</summary>
public sealed class GeometryViewer : Border
{
    private readonly GeometryCanvas _canvas = new() { MinHeight = 120 };
    private readonly Button _fit = Tool("geometry.fit", "Fit");
    private readonly Button _zoomIn = Tool("geometry.zoomIn", "+");
    private readonly Button _zoomOut = Tool("geometry.zoomOut", "-");
    private readonly TextBlock _info = new() { FontSize = 12, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _message = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(12, 4), IsVisible = false };
    private readonly StackPanel _properties = new() { Spacing = 2 };
    private readonly ScrollViewer _propertiesScroll = new() { MaxHeight = 110, IsVisible = false, Padding = new Thickness(12, 4) };
    private GeometryPreviewViewModel? _model;

    /// <summary>Creates the empty viewer.</summary>
    public GeometryViewer()
    {
        this.Bind(BackgroundProperty, this.GetResourceObservable("SquillBgBaseBrush"));
        _info.Bind(TextBlock.ForegroundProperty, _info.GetResourceObservable("SquillFg3Brush"));
        _message.Bind(TextBlock.ForegroundProperty, _message.GetResourceObservable("SquillFg3Brush"));
        AutomationProperties.SetName(_canvas, UiText.Get("geometry.canvas"));

        var tools = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Margin = new Thickness(12, 0, 6, 6) };
        tools.Children.Add(_fit);
        tools.Children.Add(_zoomIn);
        tools.Children.Add(_zoomOut);
        tools.Children.Add(_info);
        _propertiesScroll.Content = _properties;
        var top = new StackPanel();
        top.Children.Add(tools);
        top.Children.Add(_message);
        var root = new DockPanel();
        DockPanel.SetDock(top, Dock.Top);
        DockPanel.SetDock(_propertiesScroll, Dock.Bottom);
        root.Children.Add(top);
        root.Children.Add(_propertiesScroll);
        root.Children.Add(_canvas);
        Child = root;

        _fit.Click += (_, _) => _model?.ResetViewCommand.Execute(null);
        _zoomIn.Click += (_, _) => _model?.ZoomInCommand.Execute(null);
        _zoomOut.Click += (_, _) => _model?.ZoomOutCommand.Execute(null);
    }

    /// <summary>Gets the canvas (for tests).</summary>
    internal GeometryCanvas Canvas => _canvas;

    private static Button Tool(string key, string content)
    {
        var button = new Button { Classes = { "ghost" }, Height = 26, MinHeight = 26, MinWidth = 28, Padding = new Thickness(8, 0), Content = content };
        AutomationProperties.SetName(button, UiText.Get(key));
        ToolTip.SetTip(button, UiText.Get(key));
        return button;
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
        _message.IsVisible = !string.IsNullOrEmpty(message);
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
            _propertiesScroll.IsVisible = false;
            return;
        }

        _properties.Children.Add(Line(UiText.Format("geometry.featureId", feature.Id), true));
        foreach (var (key, value) in feature.Properties)
            _properties.Children.Add(Line(key + ": " + value, false));
        _propertiesScroll.IsVisible = true;
    }

    private static SelectableTextBlock Line(string text, bool bold)
    {
        var block = new SelectableTextBlock { Text = text, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal };
        block.Bind(TextBlock.ForegroundProperty, block.GetResourceObservable("SquillFgBrush"));
        return block;
    }
}
