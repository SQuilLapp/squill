using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Squill.Presentation.Localization;
using Squill.Presentation.Query;

namespace Squill.App.WinUI.Views;

/// <summary>The banner shown under the editor when the script file changed on disk while the tab holds unsaved changes: Reload or Keep mine.</summary>
internal sealed partial class DiskConflictBar : UserControl
{
    private readonly TextBlock _text = new() { Text = UiText.Get("file.changedOnDisk"), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly Button _reload = new() { Content = UiText.Get("file.reload"), Height = 28, MinHeight = 28 };
    private readonly Button _keep = new() { Content = UiText.Get("file.keepMine"), Height = 28, MinHeight = 28 };
    private readonly Border _frame = new() { Padding = new Thickness(12, 6, 12, 6), BorderThickness = new Thickness(0, 1, 0, 0) };
    private QueryTabViewModel? _tab;

    /// <summary>Creates the hidden banner.</summary>
    public DiskConflictBar()
    {
        Padding = new Thickness(0);

        Visibility = Visibility.Collapsed;
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        row.Children.Add(_text);
        row.Children.Add(_reload);
        row.Children.Add(_keep);
        Content = _frame;
        _frame.Child = row;
    }

    /// <summary>Follows another tab, or none when <see langword="null"/>.</summary>
    /// <param name="tab">The tab whose conflict this banner shows.</param>
    public void Attach(QueryTabViewModel? tab)
    {
        if (_tab is not null)
            _tab.PropertyChanged -= OnTabPropertyChanged;
        _tab = tab;
        if (tab is not null)
            tab.PropertyChanged += OnTabPropertyChanged;
        _reload.Command = tab?.ReloadFromDiskCommand;
        _keep.Command = tab?.KeepMineCommand;
        Refresh();
    }

    /// <summary>Paints the banner with the brushes of the theme it is shown in.</summary>
    public void Paint()
    {
        _frame.Background = Tokens.Brush(this, "SquillInfoSoftBrush");
        _frame.BorderBrush = Tokens.Brush(this, "SquillBorderBrush");
        _text.Foreground = Tokens.Brush(this, "SquillFgBrush");
    }

    private void OnTabPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(QueryTabViewModel.HasDiskConflict))
            DispatcherQueue?.TryEnqueue(Refresh);
    }

    private void Refresh()
    {
        Visibility = _tab?.HasDiskConflict == true ? Visibility.Visible : Visibility.Collapsed;
        Paint();
    }
}
