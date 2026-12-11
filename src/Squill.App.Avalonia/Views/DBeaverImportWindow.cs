using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Squill.Presentation.Connections;
using Squill.Presentation.Localization;

namespace Squill.App.Avalonia.Views;

/// <summary>The DBeaver import preview: one line per connection with a check box, an <c>Import (n)</c> button and, once imported, the result; <c>Enter</c> never imports.</summary>
internal sealed class DBeaverImportWindow : Window
{
    private readonly DBeaverImportViewModel _vm;

    /// <summary>Creates the window for a preview.</summary>
    /// <param name="vm">The preview to draw.</param>
    public DBeaverImportWindow(DBeaverImportViewModel vm)
    {
        _vm = vm;
        Title = UiText.Get("connections.importDBeaver.title");
        Width = 860;
        Height = 520;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        IBrush? Brush(string key) => this.TryFindResource(key, ActualThemeVariant, out var value) ? value as IBrush : null;
        Background = Brush("SquillBgRaisedBrush");
        var dim = Brush("SquillFg2Brush");

        var list = new StackPanel { Spacing = 8, Margin = new Thickness(24, 8) };
        list.Children.Add(Line(UiText.Get("connections.importDBeaver.colName"), UiText.Get("connections.importDBeaver.colEngine"), UiText.Get("connections.importDBeaver.colTarget"), UiText.Get("connections.importDBeaver.colStatus"), null, dim, FontWeight.SemiBold));
        foreach (var row in vm.Rows)
        {
            var box = new CheckBox { IsChecked = row.IsSelected, IsEnabled = row.CanSelect, MinWidth = 0 };
            box.IsCheckedChanged += (_, _) => row.IsSelected = box.IsChecked == true;
            row.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(DBeaverImportRowViewModel.IsSelected))
                    box.IsChecked = row.IsSelected;
            };
            var panel = new StackPanel { Spacing = 2 };
            panel.Children.Add(Line(row.Name, row.Engine, row.Target, row.Status, box, Brush("SquillFgBrush"), FontWeight.Normal));
            if (row.Notes.Length > 0)
                panel.Children.Add(new TextBlock { Text = row.Notes, FontSize = 11, TextWrapping = TextWrapping.Wrap, Foreground = dim, Margin = new Thickness(28, 0, 0, 0) });
            list.Children.Add(panel);
        }

        Result = new TextBlock { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Foreground = Brush("SquillFgBrush") };
        Import = new Button { Height = 30, MinHeight = 30, Classes = { "primary" } };
        Cancel = new Button { Height = 30, MinHeight = 30, Content = UiText.Get("dialog.cancel"), IsCancel = true, IsDefault = true };
        Import.Click += (_, _) => vm.ImportCommand.Execute(null);
        Cancel.Click += (_, _) => Close();

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        buttons.Children.Add(Import);
        buttons.Children.Add(Cancel);
        var footer = new DockPanel { Margin = new Thickness(24, 12, 24, 16) };
        DockPanel.SetDock(buttons, Dock.Right);
        footer.Children.Add(buttons);
        footer.Children.Add(Result);
        var root = new DockPanel();
        DockPanel.SetDock(footer, Dock.Bottom);
        root.Children.Add(footer);
        root.Children.Add(new ScrollViewer { Content = list });
        Content = root;

        vm.PropertyChanged += (_, _) => Sync();
        vm.CloseRequested += (_, _) => Close();
        Sync();
    }

    /// <summary>Gets the <c>Import (n)</c> button; hidden once the import ran.</summary>
    public Button Import { get; }

    /// <summary>Gets the <c>Cancel</c> button, which becomes <c>Close</c> after the import.</summary>
    public Button Cancel { get; }

    /// <summary>Gets the result line shown after the import.</summary>
    public TextBlock Result { get; }

    /// <summary>Shows the preview over a window and returns when it is closed.</summary>
    /// <param name="owner">The window that owns the dialog.</param>
    /// <param name="vm">The preview to draw.</param>
    /// <returns>A task that completes when the dialog is closed.</returns>
    public static Task ShowAsync(Window owner, DBeaverImportViewModel vm) => new DBeaverImportWindow(vm).ShowDialog(owner);

    private void Sync()
    {
        if (_vm.Result.Length > 0)
        {
            Import.IsVisible = false;
            Cancel.Content = UiText.Get("connections.importDBeaver.close");
            Result.Text = _vm.Result;
            return;
        }

        Import.Content = UiText.Format("connections.importDBeaver.importCount", _vm.SelectedCount);
        Import.IsEnabled = _vm.SelectedCount > 0;
    }

    private static Grid Line(string name, string engine, string target, string status, CheckBox? box, IBrush? fg, FontWeight weight)
    {
        var grid = new Grid { ColumnSpacing = 8, ColumnDefinitions = new ColumnDefinitions("28,190,100,250,190") };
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
