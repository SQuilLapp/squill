using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Squill.Platform.Assistant;
using Squill.Presentation.Assistant;
using Squill.Presentation.Localization;
using Avalonia;

namespace Squill.App.Avalonia.Views;

/// <summary>Shows the exact request the AI assistant is about to send, one expander per part; only the <c>Send</c> button sends, <c>Enter</c> and <c>Escape</c> cancel.</summary>
internal sealed class AssistantPreviewWindow : AssistantDialogWindow
{
    /// <summary>Creates the dialog.</summary>
    /// <param name="preview">The request, as it will be sent.</param>
    public AssistantPreviewWindow(AssistantPayloadPreview preview)
        : base(UiText.Get("assistant.preview.title"), 760, 640, UiText.Get("assistant.send"))
    {
        var model = new AssistantPreviewViewModel(preview);
        var head = new StackPanel { Spacing = 8, Margin = new Thickness(0, 0, 0, 8) };
        if (model.WarningText.Length > 0)
            head.Children.Add(Line(model.WarningText, "SquillDangerBrush", bold: true));
        head.Children.Add(Line(model.HeaderText, "SquillFgBrush", bold: true));
        if (model.CliNoteText.Length > 0)
            head.Children.Add(Line(model.CliNoteText, "SquillFg2Brush", size: 12));
        AddDocked(head, Dock.Top);
        AddDocked(Line(model.NoteText, "SquillFg3Brush", size: 12), Dock.Bottom).Margin = new Thickness(0, 4, 0, 8);
        AddDocked(Line(model.SummaryText, "SquillFgBrush", bold: true), Dock.Bottom).Margin = new Thickness(0, 8, 0, 0);

        var mono = this.TryFindResource("SquillFontMono", ActualThemeVariant, out var font) && font is FontFamily family ? family : FontFamily.Default;
        var parts = new StackPanel { Spacing = 6 };
        foreach (var section in model.Sections)
        {
            // AcceptsReturn first: a single-line TextBox would cut the text at its first line break.
            var text = new TextBox { AcceptsReturn = true, Text = section.Text, IsReadOnly = true, TextWrapping = TextWrapping.NoWrap, FontFamily = mono, Height = 160 };
            ScrollViewer.SetHorizontalScrollBarVisibility(text, global::Avalonia.Controls.Primitives.ScrollBarVisibility.Auto);
            parts.Children.Add(new Expander { Header = section.Title, Content = text, IsExpanded = section.IsExpanded, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch });
        }

        Body.Children.Add(new ScrollViewer { Content = parts });
    }

    private TextBlock Line(string text, string brush, bool bold = false, double size = 14) =>
        new() { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = size, FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal, Foreground = Brush(brush) };

    /// <summary>Shows the dialog over a window.</summary>
    /// <param name="owner">The window that owns the dialog.</param>
    /// <param name="preview">The request, as it will be sent.</param>
    /// <returns><see langword="true"/> when the user pressed Send.</returns>
    public static Task<bool> ShowAsync(Window owner, AssistantPayloadPreview preview) => new AssistantPreviewWindow(preview).RunAsync(owner);
}
