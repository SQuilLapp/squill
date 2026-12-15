using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Squill.Presentation.Localization;

namespace Squill.App.Avalonia.Views;

/// <summary>The consent shown when the assistant is turned on: what is sent, what is never sent and the preview rule; <c>Turn on</c> accepts.</summary>
internal sealed class AssistantConsentWindow : AssistantDialogWindow
{
    private AssistantConsentWindow(string title, string body)
        : base(title, 560, 460, UiText.Get("assistant.settings.turnOn"))
    {
        var fg = Brush("SquillFgBrush");
        var text = new SelectableTextBlock { Text = body, TextWrapping = TextWrapping.Wrap, Foreground = fg, Margin = new Thickness(0, 0, 0, 12) };
        Body.Children.Add(new ScrollViewer { Content = text });
    }

    /// <summary>Shows the consent over a window.</summary>
    /// <param name="owner">The window that owns the dialog.</param>
    /// <param name="title">The dialog title.</param>
    /// <param name="body">The consent paragraphs.</param>
    /// <returns><see langword="true"/> when the user pressed <c>Turn on</c>.</returns>
    public static Task<bool> ShowAsync(Window owner, string title, string body) => new AssistantConsentWindow(title, body).RunAsync(owner);
}
