using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Squill.Presentation.Localization;
using Squill.Presentation.Refactoring;

namespace Squill.App.Avalonia.Views;

/// <summary>The rename refactoring dialog: new name, scope check boxes, the preview of every change and Rename / Close. Enter in the name box refreshes the preview and never applies; Escape closes.</summary>
internal sealed class RenameWindow : Window
{
    private readonly RenameRefactoringViewModel _vm;
    private readonly FontFamily _mono;
    private readonly Func<string, IBrush?> _brush;

    /// <summary>Creates the window for a rename.</summary>
    /// <param name="vm">The rename to draw.</param>
    public RenameWindow(RenameRefactoringViewModel vm)
    {
        _vm = vm;
        Title = UiText.Format("rename.title", vm.Target.Name);
        Width = 720;
        Height = 640;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        _mono = this.TryFindResource("SquillFontMono", ActualThemeVariant, out var font) && font is FontFamily family ? family : FontFamily.Default;
        _brush = key => this.TryFindResource(key, ActualThemeVariant, out var value) ? value as IBrush : null;
        Background = _brush("SquillBgRaisedBrush");

        NameBox = new TextBox { Text = vm.NewName, FontFamily = _mono };
        Error = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = _brush("SquillDangerBrush"), IsVisible = false };
        Summary = new TextBlock { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Foreground = _brush("SquillFg2Brush") };
        Preview = new ListBox { Margin = new Thickness(24, 0, 24, 0) };
        Apply = new Button { Content = UiText.Get("rename.dialog.apply"), Height = 30, MinHeight = 30, IsEnabled = false, Classes = { "primary" } };
        var close = new Button { Content = UiText.Get("rename.dialog.close"), Height = 30, MinHeight = 30 };
        Apply.Click += async (_, _) => await ApplyAsync();
        close.Click += (_, _) => Close();

        var body = new StackPanel { Spacing = 12, Margin = new Thickness(24, 20, 24, 8) };
        body.Children.Add(new TextBlock { Text = UiText.Format("rename.title", vm.Target.Name), FontSize = 20, FontWeight = FontWeight.SemiBold, Foreground = _brush("SquillFgBrush") });
        body.Children.Add(new TextBlock { Text = UiText.Get("rename.dialog.newName"), Foreground = _brush("SquillFg2Brush") });
        body.Children.Add(NameBox);
        var database = new CheckBox { Content = UiText.Get("rename.scope.database"), IsChecked = vm.RenameDatabaseObject };
        database.IsCheckedChanged += (_, _) => vm.RenameDatabaseObject = database.IsChecked == true;
        body.Children.Add(database);
        foreach (var scope in vm.Scopes)
        {
            var box = new CheckBox { Content = scope.Name, IsChecked = scope.IsEnabled };
            box.IsCheckedChanged += (_, _) => scope.IsEnabled = box.IsChecked == true;
            body.Children.Add(box);
        }

        body.Children.Add(Error);
        body.Children.Add(new TextBlock { Text = UiText.Get("rename.dialog.preview"), FontSize = 12, Foreground = _brush("SquillFg3Brush") });

        var footer = new Grid { Margin = new Thickness(24, 12, 24, 16), ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto") };
        footer.Children.Add(Summary);
        Grid.SetColumn(Apply, 1);
        Grid.SetColumn(close, 2);
        Apply.Margin = new Thickness(0, 0, 8, 0);
        footer.Children.Add(Apply);
        footer.Children.Add(close);

        var root = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto") };
        root.Children.Add(body);
        Grid.SetRow(Preview, 1);
        root.Children.Add(Preview);
        Grid.SetRow(footer, 2);
        root.Children.Add(footer);
        Content = root;

        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
        Opened += (_, _) => NameBox.Focus();
    }

    /// <summary>Gets the new-name box.</summary>
    public TextBox NameBox { get; }

    /// <summary>Gets the preview list.</summary>
    public ListBox Preview { get; }

    /// <summary>Gets the Rename button.</summary>
    public Button Apply { get; }

    /// <summary>Gets the line that shows why the new name is refused.</summary>
    public TextBlock Error { get; }

    /// <summary>Gets the result line shown after the rename.</summary>
    public TextBlock Summary { get; }

    /// <summary>Shows the window over another one.</summary>
    /// <param name="owner">The window that owns the dialog.</param>
    /// <param name="vm">The rename to draw.</param>
    /// <returns>A task that completes when the window is closed.</returns>
    public static Task ShowAsync(Window owner, RenameRefactoringViewModel vm) => new RenameWindow(vm).ShowDialog(owner);

    /// <summary>Rebuilds the preview from the view-model, as Enter in the name box does.</summary>
    /// <returns>A task that completes when the list is up to date.</returns>
    public async Task RefreshAsync()
    {
        _vm.NewName = NameBox.Text ?? "";
        await _vm.RefreshPreviewAsync();
        ShowError();
        Preview.Items.Clear();
        foreach (var row in RenamePreviewRows.Flatten(_vm.Preview))
            Preview.Items.Add(Row(row));
        Apply.IsEnabled = _vm.Error.Length == 0 && _vm.Preview.Count > 0 && !_vm.IsApplied;
    }

    /// <summary>Applies the rename, as the Rename button does.</summary>
    /// <returns>A task that completes when the rename is done or refused.</returns>
    public async Task ApplyAsync()
    {
        _vm.NewName = NameBox.Text ?? "";
        Apply.IsEnabled = false;
        await _vm.ApplyAsync();
        ShowError();
        Summary.Text = _vm.Summary;
        Apply.IsEnabled = !_vm.IsApplied && _vm.Error.Length == 0;
    }

    private void ShowError()
    {
        Error.Text = _vm.Error;
        Error.IsVisible = _vm.Error.Length > 0;
    }

    private TextBlock Row(RenamePreviewRow row)
    {
        var block = new TextBlock { Text = row.Text, TextWrapping = TextWrapping.Wrap, FontSize = 12, FontFamily = _mono, Foreground = _brush("SquillFgBrush") };
        switch (row.Kind)
        {
            case RenamePreviewRowKind.Header:
                block.FontFamily = FontFamily.Default;
                block.FontSize = 13;
                block.FontWeight = FontWeight.SemiBold;
                break;
            case RenamePreviewRowKind.Line:
                block.Foreground = _brush("SquillFg3Brush");
                break;
            case RenamePreviewRowKind.Before:
                block.Foreground = _brush("SquillFg2Brush");
                break;
            case RenamePreviewRowKind.Skipped:
                block.Foreground = _brush("SquillDangerBrush");
                break;
        }

        return block;
    }

    // Enter in the name box only refreshes the preview (phase 15 rule: Enter never confirms a write); Escape closes.
    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
            Close();
        else if (e.Key == Key.Enter && NameBox.IsFocused)
            _ = RefreshAsync();
        else
            return;
        e.Handled = true;
    }
}
