using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Squill.Platform.Assistant;
using Squill.Presentation.Localization;

namespace Squill.App.Avalonia.Views;

/// <summary>Shows the exact request the AI assistant is about to send; only the <c>Send</c> button sends, <c>Enter</c> and <c>Escape</c> cancel.</summary>
internal sealed class AssistantPreviewWindow : Window
{
    private bool _send;

    /// <summary>Creates the dialog.</summary>
    /// <param name="preview">The request, as it will be sent.</param>
    public AssistantPreviewWindow(AssistantPayloadPreview preview)
    {
        Title = UiText.Get("assistant.preview.title");
        Width = 760;
        Height = 560;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        IBrush? Brush(string key) => this.TryFindResource(key, ActualThemeVariant, out var value) ? value as IBrush : null;
        Background = Brush("SquillBgRaisedBrush");

        var body = new DockPanel { Margin = new Thickness(24, 20, 24, 16), LastChildFill = true };
        // Send is never the default button: Enter anywhere in the dialog cancels.
        var send = new Button { Content = UiText.Get("assistant.send"), Height = 30, MinHeight = 30, Classes = { "primary" } };
        var cancel = new Button { Content = UiText.Get("dialog.cancel"), Height = 30, MinHeight = 30, IsCancel = true, IsDefault = true };
        send.Click += (_, _) =>
        {
            _send = true;
            Close();
        };
        cancel.Click += (_, _) => Close();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { send, cancel } };
        DockPanel.SetDock(buttons, Dock.Bottom);
        body.Children.Add(buttons);

        var head = new StackPanel { Spacing = 8, Margin = new Thickness(0, 0, 0, 8) };
        if (preview.Warning is { } warning)
        {
            var line = new TextBlock { Text = warning, TextWrapping = TextWrapping.Wrap, FontWeight = FontWeight.SemiBold };
            line.Foreground = Brush("SquillDangerBrush");
            head.Children.Add(line);
        }
        head.Children.Add(new TextBlock
        {
            Text = UiText.Format("assistant.preview.size", preview.Characters, preview.EstimatedTokens, preview.BaseUrl, preview.Settings.Model),
            TextWrapping = TextWrapping.Wrap,
            Foreground = Brush("SquillFg2Brush"),
        });
        DockPanel.SetDock(head, Dock.Top);
        body.Children.Add(head);

        var note = new TextBlock { Text = UiText.Get("assistant.preview.note"), Foreground = Brush("SquillFg3Brush"), FontSize = 12, Margin = new Thickness(0, 8, 0, 8) };
        DockPanel.SetDock(note, Dock.Bottom);
        body.Children.Add(note);

        body.Children.Add(new TextBox
        {
            Name = "PayloadBox",
            Text = preview.Text,
            IsReadOnly = true,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.NoWrap,
            FontFamily = this.TryFindResource("SquillFontMono", ActualThemeVariant, out var mono) && mono is FontFamily family ? family : FontFamily.Default,
        });
        Content = body;
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Escape)
        {
            e.Handled = true;
            Close();
        }
    }

    /// <summary>Shows the dialog over a window.</summary>
    /// <param name="owner">The window that owns the dialog.</param>
    /// <param name="preview">The request, as it will be sent.</param>
    /// <returns><see langword="true"/> when the user pressed Send.</returns>
    public static async Task<bool> ShowAsync(Window owner, AssistantPayloadPreview preview)
    {
        var window = new AssistantPreviewWindow(preview);
        await window.ShowDialog(owner);
        return window._send;
    }
}
