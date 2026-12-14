using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Squill.Presentation.Localization;
using Windows.System;

namespace Squill.App.WinUI.Views;

/// <summary>The controls and window setup the dump and restore windows share: heading and caption texts, the escape key, the file row and the log and button footer.</summary>
internal static class JobWindowParts
{
    /// <summary>Sets the title, the icon and the caption bar of a modal job window.</summary>
    /// <param name="window">The window.</param>
    /// <param name="owner">The main window.</param>
    /// <param name="root">The root grid of <paramref name="window"/>.</param>
    /// <param name="title">The window title.</param>
    public static void Begin(Window window, Window owner, FrameworkElement root, string title)
    {
        window.Title = title;
        window.AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "squill.ico"));
        CaptionBar.Follow(window, root, (FrameworkElement)owner.Content);
    }

    /// <summary>Places the window over its owner and makes the escape key cancel the job.</summary>
    /// <param name="window">The window.</param>
    /// <param name="owner">The main window.</param>
    /// <param name="root">The root grid of <paramref name="window"/>.</param>
    /// <param name="height">The window height in logical pixels.</param>
    /// <param name="cancel">Called when escape is pressed.</param>
    public static void Finish(Window window, Window owner, FrameworkElement root, int height, Action cancel)
    {
        ModalWindow.Place(window, owner, 680, height, true);
        var accelerator = new KeyboardAccelerator { Key = VirtualKey.Escape };
        accelerator.Invoked += (_, e) =>
        {
            e.Handled = true;
            cancel();
        };
        root.KeyboardAccelerators.Add(accelerator);
    }

    /// <summary>Creates a bold text in the main foreground color.</summary>
    /// <param name="root">The element the theme brush is resolved on.</param>
    /// <param name="text">The text.</param>
    /// <param name="size">The font size, or 0 for the default.</param>
    /// <returns>The text block.</returns>
    public static TextBlock Heading(FrameworkElement root, string text, double size)
    {
        var block = new TextBlock { Text = text, FontWeight = FontWeights.SemiBold };
        if (size > 0)
            block.FontSize = size;
        block.Foreground = Tokens.Brush(root, "SquillFgBrush");
        return block;
    }

    /// <summary>Creates a muted label from a localized text.</summary>
    /// <param name="root">The element the theme brush is resolved on.</param>
    /// <param name="key">The text key.</param>
    /// <returns>The text block.</returns>
    public static TextBlock Caption(FrameworkElement root, string key) => new() { Text = UiText.Get(key), Foreground = Tokens.Brush(root, "SquillFg2Brush") };

    /// <summary>Creates the file path box and its browse button in one row.</summary>
    /// <param name="file">The path box.</param>
    /// <param name="browse">Run when the browse button is clicked.</param>
    /// <returns>The row.</returns>
    public static Grid FileRow(TextBox file, Action browse)
    {
        var button = new Button { Content = UiText.Get("dump.browse") };
        button.Click += (_, _) => browse();
        var row = new Grid { ColumnSpacing = 8, ColumnDefinitions = { new ColumnDefinition(), new ColumnDefinition { Width = GridLength.Auto } } };
        row.Children.Add(file);
        Grid.SetColumn(button, 1);
        row.Children.Add(button);
        return row;
    }

    /// <summary>Lays out the scrolling body, the log and the status and button footer in the root grid.</summary>
    /// <param name="root">The root grid.</param>
    /// <param name="body">The form above the log.</param>
    /// <param name="file">The path box, focused when the window loads.</param>
    /// <param name="log">The log box.</param>
    /// <param name="status">The status text.</param>
    /// <param name="start">The start button.</param>
    /// <param name="cancel">The cancel or close button.</param>
    /// <param name="onStart">Run when start is clicked.</param>
    /// <param name="onCancel">Run when cancel is clicked.</param>
    public static void Footer(Grid root, UIElement body, TextBox file, TextBox log, TextBlock status, Button start, Button cancel, Action onStart, Action onCancel)
    {
        log.FontFamily = (FontFamily)Application.Current.Resources["SquillFontMono"];
        log.Margin = new Thickness(24, 0, 24, 0);
        status.Foreground = Tokens.Brush(root, "SquillFg2Brush");
        start.Style = (Style)Application.Current.Resources["PrimaryButtonStyle"];
        start.Click += (_, _) => onStart();
        cancel.Click += (_, _) => onCancel();
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { start, cancel } };
        var footer = new StackPanel { Spacing = 8, Padding = new Thickness(24, 12, 24, 16), Children = { status, actions } };
        root.RowDefinitions.Add(new RowDefinition());
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.Children.Add(new ScrollViewer { Content = body });
        Grid.SetRow(log, 1);
        root.Children.Add(log);
        Grid.SetRow(footer, 2);
        root.Children.Add(footer);
        root.Loaded += (_, _) => file.Focus(FocusState.Programmatic);
    }

    /// <summary>Puts the state shared by both job dialogs into the controls.</summary>
    /// <param name="file">The path box.</param>
    /// <param name="log">The log box.</param>
    /// <param name="status">The status text.</param>
    /// <param name="start">The start button.</param>
    /// <param name="cancel">The cancel or close button.</param>
    /// <param name="filePath">The path the view model holds.</param>
    /// <param name="logText">The log text.</param>
    /// <param name="statusText">The status text.</param>
    /// <param name="canStart">Whether start may run.</param>
    /// <param name="isRunning">Whether the job runs.</param>
    public static void Sync(TextBox file, TextBox log, TextBlock status, Button start, Button cancel, string filePath, string logText, string statusText, bool canStart, bool isRunning)
    {
        if (file.Text != filePath)
            file.Text = filePath;
        file.IsEnabled = !isRunning;
        log.Text = logText;
        status.Text = statusText;
        start.IsEnabled = canStart;
        cancel.Content = UiText.Get(isRunning ? "dump.cancel" : "dump.close");
    }
}
