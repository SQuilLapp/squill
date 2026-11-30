using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Squill.Presentation.Localization;
using Squill.Presentation.Query;

namespace Squill.App.WinUI.Views;

/// <summary>The question asked when a script statement fails under the Ask policy: Continue, Stop or Continue without asking again; <c>Enter</c> chooses Stop.</summary>
internal static class ScriptErrorDialog
{
    /// <summary>Shows the question over a window.</summary>
    /// <param name="root">The content of the window that owns the dialog.</param>
    /// <param name="statement">The first line of the failed statement.</param>
    /// <param name="message">The error message.</param>
    /// <returns>The choice; <see cref="ScriptErrorChoice.Stop"/> when the dialog was dismissed.</returns>
    public static async Task<ScriptErrorChoice> ShowAsync(FrameworkElement root, string statement, string message)
    {
        Microsoft.UI.Xaml.Media.Brush Brush(string key) => Tokens.Brush(root, key);
        var mono = (Microsoft.UI.Xaml.Media.FontFamily)Application.Current.Resources["SquillFontMono"];
        var choice = ScriptErrorChoice.Stop;
        var dialog = new ContentDialog { XamlRoot = root.XamlRoot, RequestedTheme = root.ActualTheme, Padding = new Thickness(0), Background = Brush("SquillBgRaisedBrush") };
        dialog.Resources["ContentDialogMaxWidth"] = 520.0;
        dialog.Resources["ContentDialogMinWidth"] = 520.0;
        var fg = Brush("SquillFgBrush");
        var danger = Brush("SquillDangerBrush");
        var body = new StackPanel { Spacing = 12, Padding = new Thickness(24, 20, 24, 8) };
        body.Children.Add(new TextBlock { Text = UiText.Get("script.ask.title"), FontSize = 20, FontWeight = FontWeights.SemiBold, Foreground = Brush("SquillFgBrush") });
        body.Children.Add(new TextBlock { Text = statement, FontFamily = mono, FontSize = 12, MaxLines = 2, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = fg });
        body.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true, Foreground = danger });

        Button Make(string text, ScriptErrorChoice result)
        {
            var button = new Button { Content = text, Height = 30, MinHeight = 30 };
            button.Click += (_, _) =>
            {
                choice = result;
                dialog.Hide();
            };
            return button;
        }

        var stop = Make(UiText.Get("script.policy.stop"), ScriptErrorChoice.Stop);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Padding = new Thickness(24, 12, 24, 20) };
        buttons.Children.Add(Make(UiText.Get("script.ask.continueAlways"), ScriptErrorChoice.ContinueAlways));
        buttons.Children.Add(Make(UiText.Get("script.policy.continue"), ScriptErrorChoice.Continue));
        buttons.Children.Add(stop);
        // Stop is the default and the dismiss answer: Enter and Escape choose it whatever has the focus.
        dialog.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Windows.System.VirtualKey.Enter)
            {
                e.Handled = true;
                dialog.Hide();
            }
        };
        dialog.Opened += (_, _) => root.DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => stop.Focus(FocusState.Keyboard));
        dialog.Content = new StackPanel { Children = { body, buttons } };
        await dialog.ShowAsync();
        return choice;
    }
}
