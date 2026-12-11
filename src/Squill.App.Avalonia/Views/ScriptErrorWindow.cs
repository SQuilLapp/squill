using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Squill.Presentation.Localization;
using Squill.Presentation.Query;

namespace Squill.App.Avalonia.Views;

/// <summary>The question asked when a script statement fails under the Ask policy: Continue, Stop or Continue without asking again; Enter and Escape choose Stop.</summary>
internal sealed class ScriptErrorWindow : Window
{
    private ScriptErrorChoice _choice = ScriptErrorChoice.Stop;

    /// <summary>Creates the window.</summary>
    /// <param name="statement">The first line of the failed statement.</param>
    /// <param name="message">The error message.</param>
    public ScriptErrorWindow(string statement, string message)
    {
        Title = UiText.Get("script.ask.title");
        Width = 520;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var mono = this.TryFindResource("SquillFontMono", ActualThemeVariant, out var font) && font is FontFamily family ? family : FontFamily.Default;
        IBrush? Brush(string key) => this.TryFindResource(key, ActualThemeVariant, out var value) ? value as IBrush : null;
        Background = Brush("SquillBgRaisedBrush");

        var body = new StackPanel { Spacing = 12, Margin = new Thickness(24, 20, 24, 8) };
        body.Children.Add(new TextBlock { Text = UiText.Get("script.ask.title"), FontSize = 20, FontWeight = FontWeight.SemiBold, Foreground = Brush("SquillFgBrush") });
        var fg = Brush("SquillFgBrush");
        var danger = Brush("SquillDangerBrush");
        body.Children.Add(new TextBlock { Text = statement, FontFamily = mono, FontSize = 12, MaxLines = 2, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = fg });
        body.Children.Add(new SelectableTextBlock { Text = message, TextWrapping = TextWrapping.Wrap, Foreground = danger });

        Button Make(string textKey, ScriptErrorChoice result)
        {
            var button = new Button { Content = UiText.Get(textKey), Height = 30, MinHeight = 30 };
            button.Click += (_, _) =>
            {
                _choice = result;
                Close();
            };
            return button;
        }

        ContinueAlways = Make("script.ask.continueAlways", ScriptErrorChoice.ContinueAlways);
        Continue = Make("script.policy.continue", ScriptErrorChoice.Continue);
        Stop = Make("script.policy.stop", ScriptErrorChoice.Stop);
        Stop.IsDefault = true;
        Stop.IsCancel = true;
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(24, 12, 24, 20), Children = { ContinueAlways, Continue, Stop } };

        // Stop is the default and the cancel answer: Enter and Escape choose it whatever has the focus.
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key is not (Key.Enter or Key.Escape))
                return;
            e.Handled = true;
            Close();
        }, RoutingStrategies.Tunnel);
        Opened += (_, _) => Stop.Focus();
        Content = new StackPanel { Children = { body, buttons } };
    }

    /// <summary>Gets the Continue, don't ask again button.</summary>
    public Button ContinueAlways { get; }

    /// <summary>Gets the Continue button.</summary>
    public Button Continue { get; }

    /// <summary>Gets the Stop button, the default and cancel one.</summary>
    public Button Stop { get; }

    /// <summary>Gets the choice once the window is closed; <see cref="ScriptErrorChoice.Stop"/> when it was dismissed.</summary>
    public ScriptErrorChoice Choice => _choice;

    /// <summary>Shows the window over another one.</summary>
    /// <param name="owner">The window that owns the dialog.</param>
    /// <param name="statement">The first line of the failed statement.</param>
    /// <param name="message">The error message.</param>
    /// <returns>The choice of the user.</returns>
    public static async Task<ScriptErrorChoice> ShowAsync(Window owner, string statement, string message)
    {
        var window = new ScriptErrorWindow(statement, message);
        await window.ShowDialog(owner);
        return window.Choice;
    }
}
