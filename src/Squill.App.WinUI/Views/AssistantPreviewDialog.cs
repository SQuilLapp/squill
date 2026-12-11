using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Squill.App.WinUI.Controls;
using Squill.Platform.Assistant;
using Squill.Presentation.Localization;

namespace Squill.App.WinUI.Views;

/// <summary>Shows the exact request the AI assistant is about to send; only the <c>Send</c> button sends, <c>Enter</c> and <c>Escape</c> cancel.</summary>
internal static class AssistantPreviewDialog
{
    /// <summary>Shows the dialog over a window.</summary>
    /// <param name="root">The content of the window that owns the dialog.</param>
    /// <param name="preview">The request, as it will be sent.</param>
    /// <returns><see langword="true"/> when the user pressed Send.</returns>
    public static async Task<bool> ShowAsync(FrameworkElement root, AssistantPayloadPreview preview)
    {
        Microsoft.UI.Xaml.Media.Brush Brush(string key) => Tokens.Brush(root, key);
        var mono = (Microsoft.UI.Xaml.Media.FontFamily)Application.Current.Resources["SquillFontMono"];
        var body = new StackPanel { Spacing = 10 };
        if (preview.Warning is { } warning)
        {
            var line = new TextBlock { Text = warning, TextWrapping = TextWrapping.Wrap, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };
            line.Foreground = Brush("SquillDangerBrush");
            body.Children.Add(line);
        }
        body.Children.Add(new TextBlock
        {
            Text = UiText.Format("assistant.preview.size", preview.Characters, preview.EstimatedTokens, preview.BaseUrl, preview.Settings.Model),
            TextWrapping = TextWrapping.Wrap,
            Foreground = Brush("SquillFg2Brush"),
        });
        body.Children.Add(new TextBox
        {
            // AcceptsReturn must be set before Text: a single-line TextBox cuts the text at its first line break.
            AcceptsReturn = true,
            Text = preview.Text,
            IsReadOnly = true,
            TextWrapping = TextWrapping.NoWrap,
            FontFamily = mono,
            Height = 320,
            MinWidth = 620,
        });
        ScrollViewer.SetHorizontalScrollBarVisibility((TextBox)body.Children[^1], ScrollBarVisibility.Auto);
        ScrollViewer.SetVerticalScrollBarVisibility((TextBox)body.Children[^1], ScrollBarVisibility.Auto);
        body.Children.Add(new TextBlock { Text = UiText.Get("assistant.preview.note"), Foreground = Brush("SquillFg3Brush"), FontSize = 12 });

        var dialog = new ContentDialog
        {
            XamlRoot = root.XamlRoot,
            RequestedTheme = root.ActualTheme,
            Title = UiText.Get("assistant.preview.title"),
            Content = body,
            PrimaryButtonText = UiText.Get("assistant.send"),
            CloseButtonText = UiText.Get("dialog.cancel"),
            // Send is never the default button: Enter anywhere in the dialog cancels.
            DefaultButton = ContentDialogButton.Close,
            Background = Brush("SquillBgRaisedBrush"),
        };
        dialog.Resources["ContentDialogMaxWidth"] = 760.0;
        dialog.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Windows.System.VirtualKey.Enter)
            {
                e.Handled = true;
                dialog.Hide();
            }
        };
        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }
}
