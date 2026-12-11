using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Squill.Presentation.Connections;
using Squill.Presentation.Localization;

namespace Squill.App.WinUI.Views;

/// <summary>The DBeaver import preview: one line per connection with a check box, an <c>Import (n)</c> button and, once imported, the result; <c>Enter</c> never imports.</summary>
internal static class DBeaverImportDialog
{
    /// <summary>Shows the preview over a window and returns when it is closed.</summary>
    /// <param name="root">The content of the window that owns the dialog.</param>
    /// <param name="vm">The preview to draw.</param>
    /// <returns>A task that completes when the dialog is closed.</returns>
    public static async Task ShowAsync(FrameworkElement root, DBeaverImportViewModel vm)
    {
        Microsoft.UI.Xaml.Media.Brush Brush(string key) => Tokens.Brush(root, key);
        var dialog = new ContentDialog
        {
            XamlRoot = root.XamlRoot,
            RequestedTheme = root.ActualTheme,
            Title = UiText.Get("connections.importDBeaver.title"),
            CloseButtonText = UiText.Get("dialog.cancel"),
            DefaultButton = ContentDialogButton.Close,
            Background = Brush("SquillBgRaisedBrush"),
        };
        dialog.Resources["ContentDialogMaxWidth"] = 820.0;
        dialog.Resources["ContentDialogMinWidth"] = 820.0;

        var dim = Brush("SquillFg2Brush");
        // Rows are added one by one (a bound list source fails under Native AOT).
        var list = new StackPanel { Spacing = 8 };
        list.Children.Add(Line(UiText.Get("connections.importDBeaver.colName"), UiText.Get("connections.importDBeaver.colEngine"), UiText.Get("connections.importDBeaver.colTarget"), UiText.Get("connections.importDBeaver.colStatus"), null, dim, FontWeights.SemiBold));
        foreach (var row in vm.Rows)
        {
            var box = new CheckBox { IsChecked = row.IsSelected, IsEnabled = row.CanSelect, MinWidth = 0, Padding = new Thickness(0) };
            box.Checked += (_, _) => row.IsSelected = true;
            box.Unchecked += (_, _) => row.IsSelected = false;
            row.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(DBeaverImportRowViewModel.IsSelected))
                    box.IsChecked = row.IsSelected;
            };
            var panel = new StackPanel { Spacing = 2 };
            panel.Children.Add(Line(row.Name, row.Engine, row.Target, row.Status, box, Brush("SquillFgBrush"), FontWeights.Normal));
            if (row.Notes.Length > 0)
                panel.Children.Add(new TextBlock { Text = row.Notes, FontSize = 11, TextWrapping = TextWrapping.Wrap, Foreground = dim, Margin = new Thickness(28, 0, 0, 0) });
            list.Children.Add(panel);
        }

        var result = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Brush("SquillFgBrush"), Visibility = Visibility.Collapsed };
        var body = new StackPanel { Spacing = 12 };
        body.Children.Add(new ScrollViewer { MaxHeight = 380, Content = list });
        body.Children.Add(result);
        dialog.Content = body;

        void Sync()
        {
            if (vm.Result.Length > 0)
            {
                dialog.PrimaryButtonText = "";
                dialog.CloseButtonText = UiText.Get("connections.importDBeaver.close");
                result.Text = vm.Result;
                result.Visibility = Visibility.Visible;
                return;
            }

            dialog.PrimaryButtonText = UiText.Format("connections.importDBeaver.importCount", vm.SelectedCount);
            dialog.IsPrimaryButtonEnabled = vm.SelectedCount > 0;
        }

        vm.PropertyChanged += (_, _) => Sync();
        vm.CloseRequested += (_, _) => dialog.Hide();
        Sync();
        dialog.PrimaryButtonClick += (_, e) =>
        {
            e.Cancel = true; // the dialog stays open to show the result
            vm.ImportCommand.Execute(null);
        };
        await dialog.ShowAsync();
    }

    private static Grid Line(string name, string engine, string target, string status, CheckBox? box, Microsoft.UI.Xaml.Media.Brush fg, Windows.UI.Text.FontWeight weight)
    {
        var grid = new Grid { ColumnSpacing = 8 };
        foreach (var width in new[] { 28.0, 190.0, 90.0, 260.0, 120.0 })
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(width) });
        if (box is not null)
            grid.Children.Add(box);
        var i = 1;
        foreach (var text in new[] { name, engine, target, status })
        {
            var block = new TextBlock { Text = text, Foreground = fg, FontWeight = weight, TextTrimming = TextTrimming.CharacterEllipsis };
            Grid.SetColumn(block, i++);
            grid.Children.Add(block);
        }

        return grid;
    }
}
