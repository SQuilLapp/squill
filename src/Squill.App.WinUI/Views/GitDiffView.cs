using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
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
        Content = _text;
    }

    /// <summary>Gets the text box that shows the diff.</summary>
    public TextBox Text => _text;

    /// <summary>Sets the diff to show.</summary>
    public GitDiffViewModel? ViewModel
    {
        set => _text.Text = value?.UnifiedText ?? "";
    }
}
