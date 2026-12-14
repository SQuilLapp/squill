using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Squill.App.WinUI.Services;
using Squill.Presentation.Localization;
using Squill.Presentation.Query;
using Squill.Presentation.Results;
using Windows.System;

namespace Squill.App.WinUI.Views;

/// <summary>The search box of the result header. Full form: the box inline. Compact form: an icon button whose flyout hosts the very same box.</summary>
internal sealed partial class ResultSearchBox : UserControl
{
    private static readonly TimeSpan SearchDelay = TimeSpan.FromMilliseconds(150);

    private readonly TextBox _search = new() { Height = 28, MinHeight = 28, Width = 220, Padding = new Thickness(28, 3, 64, 3), PlaceholderText = UiText.Get("results.filter.search.placeholder"), VerticalAlignment = VerticalAlignment.Center };
    private readonly ContentControl _shortcut = new() { Content = "Ctrl+F", Style = (Style)Application.Current.Resources["KeyboardChipStyle"], HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0), IsHitTestVisible = false };
    private readonly Button _clear = new() { Style = (Style)Application.Current.Resources["IconButtonStyle"], Width = 22, Height = 22, MinHeight = 22, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 3, 0), Visibility = Visibility.Collapsed };
    private readonly Button _iconButton = new() { Style = (Style)Application.Current.Resources["IconButtonStyle"], Visibility = Visibility.Collapsed, VerticalAlignment = VerticalAlignment.Center };
    private readonly Grid _box = new();
    private readonly Grid _host = new();
    private readonly Flyout _flyout = new() { Placement = FlyoutPlacementMode.BottomEdgeAlignedRight };
    private readonly List<(FrameworkElement Icon, string Brush)> _icons = [];
    private readonly FrameworkElement _buttonIcon;
    private ResultViewState? _state;
    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _timer;
    private bool _syncing;
    private bool _compact;

    /// <summary>Creates the box in its full form.</summary>
    public ResultSearchBox()
    {
        var searchIcon = Track(Icons.Create("SquillIconSearch", 13, Tokens.Brush("SquillFg3Brush")), "SquillFg3Brush");
        searchIcon.HorizontalAlignment = HorizontalAlignment.Left;
        searchIcon.VerticalAlignment = VerticalAlignment.Center;
        searchIcon.Margin = new Thickness(9, 0, 0, 0);
        searchIcon.IsHitTestVisible = false;
        _clear.Content = Track(Icons.Create("SquillIconClose", 10, Tokens.Brush("SquillFg2Brush")), "SquillFg2Brush");
        _box.Children.Add(_search);
        _box.Children.Add(searchIcon);
        _box.Children.Add(_shortcut);
        _box.Children.Add(_clear);
        _host.Children.Add(_box);
        _buttonIcon = Track(Icons.Create("SquillIconSearch", 14, Tokens.Brush("SquillFg2Brush")), "SquillFg2Brush");
        _iconButton.Content = _buttonIcon;
        _iconButton.Flyout = _flyout;
        _flyout.Opening += (_, _) =>
        {
            _host.Children.Remove(_box);
            _flyout.Content = _box;
        };
        _flyout.Opened += (_, _) => _search.Focus(FocusState.Programmatic);
        _flyout.Closed += (_, _) => ReturnBox();
        Content = new Grid { Children = { _host, _iconButton } };
        ToolTipService.SetToolTip(_clear, UiText.Get("results.filter.clear"));
        AutomationProperties.SetName(_search, UiText.Get("results.filter.search.placeholder"));
        AutomationProperties.SetName(_clear, UiText.Get("results.filter.clear"));
        AutomationProperties.SetName(_iconButton, UiText.Get("results.filter.search.placeholder"));
        _search.TextChanged += OnSearchTextChanged;
        _clear.Click += (_, _) => _search.Text = "";
        _search.KeyDown += (_, e) =>
        {
            if (e.Key == VirtualKey.Escape)
                _search.Text = "";
        };
        Loaded += (_, _) => Paint();
        ActualThemeChanged += (_, _) => Paint();
        RefreshHints();
    }

    /// <summary>Binds the box to the view state of a grid result, or hides it for <see langword="null"/>.</summary>
    /// <param name="state">The state to draw.</param>
    public void Attach(ResultViewState? state)
    {
        if (_state is not null)
            _state.PropertyChanged -= OnStateChanged;
        _timer?.Stop();
        _state = state;
        Visibility = state is null ? Visibility.Collapsed : Visibility.Visible;
        if (state is not null)
            state.PropertyChanged += OnStateChanged;
        ShowSearch();
        ShowBlocked();
    }

    /// <summary>Switches between the inline box and the icon button with its flyout.</summary>
    /// <param name="compact"><see langword="true"/> for the icon button.</param>
    public void SetCompact(bool compact)
    {
        if (_compact == compact)
            return;
        _compact = compact;
        _flyout.Hide();
        _flyout.Content = null;
        _host.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        _iconButton.Visibility = compact ? Visibility.Visible : Visibility.Collapsed;
        _host.Children.Remove(_box);
        if (!compact)
            _host.Children.Add(_box);
        ShowSearchAdornments();
    }

    /// <summary>Measures the desired width of one of the two forms.</summary>
    /// <param name="compact">The form to measure.</param>
    /// <returns>The width in logical pixels.</returns>
    public double MeasureWidth(bool compact)
    {
        FrameworkElement element = compact ? _iconButton : _box;
        var shown = element.Visibility;
        element.Visibility = Visibility.Visible;
        element.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
        var width = element.DesiredSize.Width;
        element.Visibility = shown;
        return width;
    }

    /// <summary>Moves the focus to the search box, opening the flyout in the compact form.</summary>
    public void FocusSearch()
    {
        if (Visibility != Visibility.Visible)
            return;
        if (_compact)
            _flyout.ShowAt(_iconButton);
        else
            _search.Focus(FocusState.Keyboard);
    }

    /// <summary>Updates the keymap chip and the tooltip after the gesture of <c>grid.find</c> changed.</summary>
    public void RefreshHints()
    {
        _shortcut.Content = KeymapInput.Display("grid.find");
        ToolTipService.SetToolTip(_iconButton, ResultHeaderText.WithShortcut(UiText.Get("results.filter.search.placeholder"), KeymapInput.Display("grid.find")));
    }

    private FrameworkElement Track(FrameworkElement icon, string brush)
    {
        _icons.Add((icon, brush));
        return icon;
    }

    // The box has one parent at a time: back inline once the flyout is gone, unless the compact form is on.
    private void ReturnBox()
    {
        _flyout.Content = null;
        if (!_compact && !_host.Children.Contains(_box))
            _host.Children.Add(_box);
    }

    private void Paint()
    {
        foreach (var (icon, brush) in _icons)
            Icons.SetStroke(icon, Tokens.Brush(this, brush));
        ShowSearchAdornments();
    }

    private void OnStateChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ResultViewState.CanChange))
            ShowBlocked();
        else if (e.PropertyName is nameof(ResultViewState.SearchText))
            ShowSearch();
    }

    private void ShowBlocked()
    {
        var blocked = _state?.CanChange == false;
        _search.IsEnabled = !blocked || _search.Text.Length > 0;
        _iconButton.IsEnabled = _search.IsEnabled;
        ToolTipService.SetToolTip(_search, blocked ? _state!.BlockedReason : null);
    }

    // The view-model is the source of truth: it clears the text when the filters are cleared.
    private void ShowSearch()
    {
        var text = _state?.SearchText ?? "";
        if (_search.Text != text)
        {
            _syncing = true;
            _search.Text = text;
            _syncing = false;
        }

        ShowSearchAdornments();
    }

    private void ShowSearchAdornments()
    {
        var empty = _search.Text.Length == 0;
        _shortcut.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        _clear.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
        Icons.SetStroke(_buttonIcon, Tokens.Brush(this, empty ? "SquillFg2Brush" : "SquillAccentBrush"));
    }

    private void OnSearchTextChanged(object sender, TextChangedEventArgs e)
    {
        ShowSearchAdornments();
        if (_syncing || _state is null)
            return;
        _timer ??= CreateTimer();
        _timer.Stop();
        _timer.Start();
    }

    private Microsoft.UI.Dispatching.DispatcherQueueTimer CreateTimer()
    {
        var timer = DispatcherQueue.CreateTimer();
        timer.Interval = SearchDelay;
        timer.IsRepeating = false;
        timer.Tick += (_, _) =>
        {
            if (_state is not null)
                _state.SearchText = _search.Text;
        };
        return timer;
    }
}
