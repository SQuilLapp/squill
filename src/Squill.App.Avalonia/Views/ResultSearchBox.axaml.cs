using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Squill.App.Avalonia.Services;
using Squill.Presentation.Localization;
using Squill.Presentation.Query;
using Squill.Presentation.Results;
using System.ComponentModel;

namespace Squill.App.Avalonia.Views;

/// <summary>The search box of the result header. Full form: the box inline. Compact form: an icon button whose flyout hosts the very same box.</summary>
public sealed partial class ResultSearchBox : UserControl
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(150) };
    private ResultViewState? _state;
    private bool _syncing;
    private bool _compact;

    /// <summary>Creates the box in its full form, hidden until <see cref="Attach"/> gives it a state.</summary>
    public ResultSearchBox()
    {
        InitializeComponent();
        AutomationProperties.SetName(Search, UiText.Get("results.filter.search.placeholder"));
        AutomationProperties.SetName(ClearSearch, UiText.Get("results.filter.clear"));
        AutomationProperties.SetName(IconButton, UiText.Get("results.filter.search.placeholder"));
        KeymapInput.Follow(this, RefreshHints);
        Search.TextChanged += OnSearchTextChanged;
        Search.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
                Search.Text = "";
        };
        ClearSearch.Click += (_, _) => Search.Text = "";
        _timer.Tick += (_, _) =>
        {
            _timer.Stop();
            if (_state is not null)
                _state.SearchText = Search.Text ?? "";
        };
    }

    /// <summary>Binds the box to the view state of a grid result, or hides it for <see langword="null"/>.</summary>
    /// <param name="state">The state to draw.</param>
    public void Attach(ResultViewState? state)
    {
        if (_state is not null)
            _state.PropertyChanged -= OnStateChanged;
        _timer.Stop();
        _state = state;
        IsVisible = state is not null;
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
        ((Flyout)IconButton.Flyout!).Hide();
        Host.IsVisible = !compact;
        IconButton.IsVisible = compact;
        Host.Children.Remove(Search);
        if (!compact)
        {
            Host.Children.Add(Search);
            RefreshAdornments();
        }

        ShowSearchAdornments();
    }

    /// <summary>Measures the desired width of one of the two forms.</summary>
    /// <param name="compact">The form to measure.</param>
    /// <returns>The width in logical pixels.</returns>
    public double MeasureWidth(bool compact)
    {
        Control element = compact ? IconButton : Search;
        var shown = element.IsVisible;
        element.IsVisible = true;
        element.Measure(global::Avalonia.Size.Infinity);
        var width = element.DesiredSize.Width;
        element.IsVisible = shown;
        return width;
    }

    /// <summary>Moves the focus to the search box, opening the flyout in the compact form.</summary>
    public void FocusSearch()
    {
        if (!IsVisible)
            return;
        if (_compact)
            ((Flyout)IconButton.Flyout!).ShowAt(IconButton);
        else
            Search.Focus();
    }

    /// <summary>Updates the keymap chip and the tooltip after the gesture of <c>grid.find</c> changed.</summary>
    public void RefreshHints()
    {
        KeymapInput.Show(ShortcutText, "grid.find");
        ToolTip.SetTip(IconButton, ResultHeaderText.WithShortcut(UiText.Get("results.filter.search.placeholder"), KeymapInput.Display("grid.find")));
    }

    // The box has one parent at a time: it moves into the flyout while it is open and back inline after.
    private void OnFlyoutOpening(object? sender, EventArgs e)
    {
        Host.Children.Remove(Search);
        ((Flyout)sender!).Content = Search;
    }

    private void OnFlyoutOpened(object? sender, EventArgs e)
    {
        RefreshAdornments();
        Search.Focus();
    }

    // A TextBox that left the tree and came back keeps its inner icon and chip out of the new template (seen in the published app): set them again.
    private void RefreshAdornments()
    {
        var (left, right) = (Search.InnerLeftContent, Search.InnerRightContent);
        (Search.InnerLeftContent, Search.InnerRightContent) = (null, null);
        (Search.InnerLeftContent, Search.InnerRightContent) = (left, right);
    }

    private void OnFlyoutClosed(object? sender, EventArgs e)
    {
        ((Flyout)sender!).Content = null;
        if (_compact || Host.Children.Contains(Search))
            return;
        Host.Children.Add(Search);
        RefreshAdornments();
    }

    private void OnStateChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ResultViewState.CanChange))
            ShowBlocked();
        else if (e.PropertyName is nameof(ResultViewState.SearchText))
            ShowSearch();
    }

    private void ShowBlocked()
    {
        var blocked = _state?.CanChange == false;
        Search.IsEnabled = !blocked || !string.IsNullOrEmpty(Search.Text);
        IconButton.IsEnabled = Search.IsEnabled;
        ToolTip.SetShowOnDisabled(Search, true);
        ToolTip.SetTip(Search, blocked ? _state!.BlockedReason : null);
    }

    // The view-model is the source of truth: it clears the text when the filters are cleared.
    private void ShowSearch()
    {
        var text = _state?.SearchText ?? "";
        if ((Search.Text ?? "") != text)
        {
            _syncing = true;
            Search.Text = text;
            _syncing = false;
        }

        ShowSearchAdornments();
    }

    private void ShowSearchAdornments()
    {
        var empty = string.IsNullOrEmpty(Search.Text);
        Shortcut.IsVisible = empty;
        ClearSearch.IsVisible = !empty;
        IconPath.Bind(global::Avalonia.Controls.Shapes.Shape.StrokeProperty, this.GetResourceObservable(empty ? "SquillFg2Brush" : "SquillAccentBrush"));
    }

    private void OnSearchTextChanged(object? sender, TextChangedEventArgs e)
    {
        ShowSearchAdornments();
        if (_syncing || _state is null)
            return;
        _timer.Stop();
        _timer.Start();
    }
}
