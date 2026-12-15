using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Squill.App.WinUI.Controls;
using Squill.Platform.Assistant;
using Squill.Presentation.Assistant;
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
        var model = new AssistantPreviewViewModel(preview);
        var body = new StackPanel { Spacing = 10, Width = 680 };
        TextBlock Line(string text, string brush, bool bold = false, double size = 14) => new()
        {
            Text = text,
            TextWrapping = TextWrapping.Wrap,
            FontSize = size,
            FontWeight = bold ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal,
            Foreground = Brush(brush),
        };
        if (model.WarningText.Length > 0)
            body.Children.Add(Line(model.WarningText, "SquillDangerBrush", bold: true));
        body.Children.Add(Line(model.HeaderText, "SquillFgBrush", bold: true));
        if (model.CliNoteText.Length > 0)
            body.Children.Add(Line(model.CliNoteText, "SquillFg2Brush", size: 12));
        var parts = new StackPanel { Spacing = 6 };
        foreach (var section in model.Sections)
        {
            var text = new TextBox
            {
                // AcceptsReturn must be set before Text: a single-line TextBox cuts the text at its first line break.
                AcceptsReturn = true,
                Text = section.Text,
                IsReadOnly = true,
                TextWrapping = TextWrapping.NoWrap,
                FontFamily = mono,
                Height = 160,
            };
            ScrollViewer.SetHorizontalScrollBarVisibility(text, ScrollBarVisibility.Auto);
            ScrollViewer.SetVerticalScrollBarVisibility(text, ScrollBarVisibility.Auto);
            parts.Children.Add(new Expander { Header = section.Title, Content = text, IsExpanded = section.IsExpanded, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch });
        }

        body.Children.Add(new ScrollViewer { MaxHeight = 480, Content = parts });
        body.Children.Add(Line(model.SummaryText, "SquillFgBrush", bold: true));
        body.Children.Add(Line(model.NoteText, "SquillFg3Brush", size: 12));

        var dialog = new ContentDialog
        {
            XamlRoot = root.XamlRoot,
            RequestedTheme = root.ActualTheme,
            Title = UiText.Get("assistant.preview.title"),
            Content = body,
            PrimaryButtonText = UiText.Get("assistant.send"),
            PrimaryButtonStyle = (Style)Application.Current.Resources["PrimaryButtonStyle"],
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
