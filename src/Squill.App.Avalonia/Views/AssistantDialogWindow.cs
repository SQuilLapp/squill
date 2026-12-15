using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Squill.Presentation.Localization;

namespace Squill.App.Avalonia.Views;

/// <summary>Base of the assistant's modal windows (preview, fix review, consent): a primary button and <c>Cancel</c>, where <c>Enter</c> and <c>Escape</c> always cancel.</summary>
internal abstract class AssistantDialogWindow : Window
{
    private bool _accepted;

    /// <summary>Creates the window with its footer.</summary>
    /// <param name="title">The window title.</param>
    /// <param name="width">The window width.</param>
    /// <param name="height">The window height.</param>
    /// <param name="primaryText">The text of the primary button, which accepts the dialog.</param>
    protected AssistantDialogWindow(string title, double width, double height, string primaryText)
    {
        Title = title;
        Width = width;
        Height = height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Brush("SquillBgRaisedBrush");
        // The primary button is never the default one: Enter anywhere in the dialog cancels.
        var primary = new Button { Content = primaryText, Height = 30, MinHeight = 30, Classes = { "primary" } };
        var cancel = new Button { Content = UiText.Get("dialog.cancel"), Height = 30, MinHeight = 30, IsCancel = true, IsDefault = true };
        primary.Click += (_, _) => Accept();
        cancel.Click += (_, _) => Close();
        var footer = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { primary, cancel } };
        DockPanel.SetDock(footer, Dock.Bottom);
        Body.Children.Add(footer);
        Content = Body;
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
    }

    /// <summary>Gets the docked layout: the footer is already at the bottom, the last child added fills the rest.</summary>
    protected DockPanel Body { get; } = new() { Margin = new Thickness(24, 20, 24, 16), LastChildFill = true };

    /// <summary>Called when the primary button is pressed, before the window closes.</summary>
    protected virtual void OnAccepted()
    {
    }

    /// <summary>Gets a theme brush.</summary>
    /// <param name="key">The resource key.</param>
    /// <returns>The brush, or <see langword="null"/> when the theme does not define it.</returns>
    protected IBrush? Brush(string key) => this.TryFindResource(key, ActualThemeVariant, out var value) ? value as IBrush : null;

    /// <summary>Adds a docked child and returns it.</summary>
    /// <param name="control">The control to dock.</param>
    /// <param name="side">Where to dock it.</param>
    /// <returns>The same control.</returns>
    protected T AddDocked<T>(T control, Dock side)
        where T : Control
    {
        DockPanel.SetDock(control, side);
        Body.Children.Add(control);
        return control;
    }

    /// <summary>Shows the window modally.</summary>
    /// <param name="owner">The owner window.</param>
    /// <returns><see langword="true"/> when the primary button closed it.</returns>
    protected async Task<bool> RunAsync(Window owner)
    {
        await ShowDialog(owner);
        return _accepted;
    }

    private void Accept()
    {
        _accepted = true;
        OnAccepted();
        Close();
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Escape)
        {
            e.Handled = true;
            Close();
        }
    }
}
