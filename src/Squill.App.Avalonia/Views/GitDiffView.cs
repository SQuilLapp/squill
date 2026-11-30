using Avalonia.Controls;
using Avalonia.Media;
using Squill.Presentation.Panels;

namespace Squill.App.Avalonia.Views;

/// <summary>The diff tab of a script file against <c>HEAD</c>: a read-only mono text view of <see cref="GitDiffViewModel.UnifiedText"/> (lines start with <c>-</c>, <c>+</c> or a space).</summary>
public sealed class GitDiffView : UserControl
{
    private readonly TextBox _text = new() { IsReadOnly = true, AcceptsReturn = true, BorderThickness = new global::Avalonia.Thickness(0), Name = "DiffText" };

    /// <summary>Creates the empty view.</summary>
    public GitDiffView()
    {
        if (this.TryFindResource("SquillFontMono", ActualThemeVariant, out var font) && font is FontFamily family)
            _text.FontFamily = family;
        Content = _text;
        DataContextChanged += (_, _) => _text.Text = (DataContext as GitDiffViewModel)?.UnifiedText ?? "";
    }

    /// <summary>Gets the text box that shows the diff.</summary>
    public TextBox Text => _text;
}
