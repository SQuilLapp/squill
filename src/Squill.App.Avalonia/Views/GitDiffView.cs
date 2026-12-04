using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Squill.Presentation.Localization;
using Squill.Presentation.Panels;

namespace Squill.App.Avalonia.Views;

/// <summary>The diff tab of a script file against <c>HEAD</c>: a read-only mono text view of <see cref="GitDiffViewModel.UnifiedText"/> (lines start with <c>-</c>, <c>+</c> or a space).</summary>
public sealed class GitDiffView : UserControl
{
    private readonly TextBox _text = new() { IsReadOnly = true, AcceptsReturn = true, BorderThickness = new global::Avalonia.Thickness(0), VerticalContentAlignment = VerticalAlignment.Top, Name = "DiffText" };

    /// <summary>Creates the empty view.</summary>
    public GitDiffView()
    {
        _text.Bind(TemplatedControl.FontFamilyProperty, _text.GetResourceObservable("SquillFontMono"));
        var restore = new Button { Name = "RestoreButton", HorizontalAlignment = HorizontalAlignment.Left, Margin = new global::Avalonia.Thickness(8, 6), Content = UiText.Get("localHistory.restore") };
        DockPanel.SetDock(restore, Dock.Top);
        Content = new DockPanel { Children = { restore, _text } };
        DataContextChanged += (_, _) =>
        {
            var vm = DataContext as GitDiffViewModel;
            _text.Text = vm?.UnifiedText ?? "";
            restore.IsVisible = vm?.CanRestore == true;
            restore.Command = vm?.RestoreCommand;
        };
    }

    /// <summary>Gets the text box that shows the diff.</summary>
    public TextBox Text => _text;
}
