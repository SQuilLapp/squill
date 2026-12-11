using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Squill.Presentation.Localization;
using Squill.Presentation.Panels;

namespace Squill.App.WinUI.Views;

/// <summary>The diff tab of a script file against <c>HEAD</c>: a read-only mono text view of <see cref="GitDiffViewModel.UnifiedText"/> (lines start with <c>-</c>, <c>+</c> or a space).</summary>
public sealed partial class GitDiffView : UserControl
{
    private readonly TextBox _text = new()
    {
        IsReadOnly = true,
        AcceptsReturn = true,
        TextWrapping = TextWrapping.NoWrap,
        BorderThickness = new Thickness(0),
        FontFamily = (Microsoft.UI.Xaml.Media.FontFamily)Application.Current.Resources["SquillFontMono"],
    };

    /// <summary>Creates the empty view.</summary>
    public GitDiffView()
    {
        _restore.Content = UiText.Get("localHistory.restore");
        _restore.Margin = new Thickness(8, 6, 8, 6);
        _restore.Visibility = Visibility.Collapsed;
        var grid = new Grid { RowDefinitions = { new RowDefinition { Height = GridLength.Auto }, new RowDefinition() } };
        grid.Children.Add(_restore);
        Grid.SetRow(_text, 1);
        grid.Children.Add(_text);
        Content = grid;
    }

    private readonly Button _restore = new() { Name = "RestoreButton" };

    /// <summary>Gets the text box that shows the diff.</summary>
    public TextBox Text => _text;

    /// <summary>Sets the diff to show.</summary>
    public GitDiffViewModel? ViewModel
    {
        set
        {
            _text.Text = value?.UnifiedText ?? "";
            _restore.Visibility = value?.CanRestore == true ? Visibility.Visible : Visibility.Collapsed;
            _restore.Command = value?.RestoreCommand;
        }
    }
}
