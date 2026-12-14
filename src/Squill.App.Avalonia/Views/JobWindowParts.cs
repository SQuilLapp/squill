using Avalonia.Controls;
using Avalonia.Layout;
using Squill.Presentation.Localization;

namespace Squill.App.Avalonia.Views;

/// <summary>The controls the dump and restore windows share: the muted caption, the file row, the log and button layout and the state sync.</summary>
internal static class JobWindowParts
{
    /// <summary>Creates a muted label from a localized text.</summary>
    /// <param name="key">The text key.</param>
    /// <returns>The text block.</returns>
    public static TextBlock Caption(string key) => new TextBlock { Text = UiText.Get(key) }.Paint(TextBlock.ForegroundProperty, "SquillFg2Brush");

    /// <summary>Creates the file path box and its browse button in one row.</summary>
    /// <param name="file">The path box.</param>
    /// <param name="browse">Run when the browse button is clicked.</param>
    /// <returns>The row.</returns>
    public static Grid FileRow(TextBox file, Action browse)
    {
        var button = new Button { Content = UiText.Get("dump.browse") };
        button.Click += (_, _) => browse();
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8 };
        row.Children.Add(file);
        Grid.SetColumn(button, 1);
        row.Children.Add(button);
        return row;
    }

    /// <summary>Lays out the form, the log and the status and button footer of a job window.</summary>
    /// <param name="top">The form above the log.</param>
    /// <param name="log">The log box.</param>
    /// <param name="status">The status text.</param>
    /// <param name="start">The start button.</param>
    /// <param name="cancel">The cancel or close button.</param>
    /// <param name="onStart">Run when start is clicked.</param>
    /// <param name="onCancel">Run when cancel is clicked.</param>
    /// <returns>The content of the window.</returns>
    public static Grid Layout(StackPanel top, TextBox log, TextBlock status, Button start, Button cancel, Action onStart, Action onCancel)
    {
        start.Click += (_, _) => onStart();
        cancel.Click += (_, _) => onCancel();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { start, cancel } };
        var grid = new Grid { Margin = new global::Avalonia.Thickness(16), RowDefinitions = new RowDefinitions("Auto,*,Auto,Auto"), RowSpacing = 8 };
        grid.Children.Add(top);
        Grid.SetRow(log, 1);
        grid.Children.Add(log);
        Grid.SetRow(status, 2);
        grid.Children.Add(status);
        Grid.SetRow(buttons, 3);
        grid.Children.Add(buttons);
        return grid;
    }

    /// <summary>Puts the state shared by both job dialogs into the controls.</summary>
    /// <param name="method">The method box.</param>
    /// <param name="notice">The notice text.</param>
    /// <param name="file">The path box.</param>
    /// <param name="log">The log box.</param>
    /// <param name="status">The status text.</param>
    /// <param name="start">The start button.</param>
    /// <param name="cancel">The cancel or close button.</param>
    /// <param name="vm">The state, as plain values.</param>
    public static void Sync(ComboBox method, TextBlock notice, TextBox file, TextBox log, TextBlock status, Button start, Button cancel, JobState vm)
    {
        method.SelectedIndex = vm.MethodIndex;
        method.IsEnabled = !vm.IsRunning;
        notice.Text = vm.Notice;
        notice.IsVisible = vm.Notice.Length > 0;
        if (file.Text != vm.FilePath)
            file.Text = vm.FilePath;
        file.IsEnabled = !vm.IsRunning;
        log.Text = vm.Log;
        status.Text = vm.Status;
        start.IsEnabled = vm.CanStart;
        cancel.Content = UiText.Get(vm.IsRunning ? "dump.cancel" : "dump.close");
    }

    /// <summary>The values of a dump or restore dialog that the shared sync reads.</summary>
    /// <param name="MethodIndex">The selected method.</param>
    /// <param name="IsRunning">Whether the job runs.</param>
    /// <param name="Notice">The notice under the method.</param>
    /// <param name="FilePath">The file path.</param>
    /// <param name="Log">The log text.</param>
    /// <param name="Status">The status text.</param>
    /// <param name="CanStart">Whether start may run.</param>
    public readonly record struct JobState(int MethodIndex, bool IsRunning, string Notice, string FilePath, string Log, string Status, bool CanStart);
}
