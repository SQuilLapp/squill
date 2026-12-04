using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Squill.Presentation.Localization;
using Squill.Presentation.Refactoring;
using Windows.System;

namespace Squill.App.WinUI.Views;

/// <summary>
/// The rename refactoring dialog in its own modal window (a content dialog would clash with the production confirmation it opens): new name,
/// scope check boxes, the preview of every change and <c>Rename</c> / <c>Close</c>. <c>Enter</c> in the name box refreshes the preview and never applies.
/// </summary>
public sealed partial class RenameWindow : Window
{
    private readonly Window _owner;
    private readonly RenameRefactoringViewModel _vm;
    private readonly TaskCompletionSource _closed = new();
    private readonly Microsoft.UI.Xaml.Media.FontFamily _mono = (Microsoft.UI.Xaml.Media.FontFamily)Application.Current.Resources["SquillFontMono"];
    private readonly TextBox _name = new();
    private readonly TextBlock _error = new() { TextWrapping = TextWrapping.Wrap };
    private readonly ListView _preview = new() { SelectionMode = ListViewSelectionMode.None };
    private readonly TextBlock _summary = new() { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _apply = new() { Height = 30, MinHeight = 30 };
    private readonly Button _close = new() { Height = 30, MinHeight = 30 };

    /// <summary>Creates the window and places it over the main window.</summary>
    /// <param name="owner">The main window; it stays disabled while this window is open.</param>
    /// <param name="vm">The rename to draw.</param>
    public RenameWindow(Window owner, RenameRefactoringViewModel vm)
    {
        InitializeComponent();
        _owner = owner;
        _vm = vm;
        Title = UiText.Format("rename.title", vm.Target.Name);
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "squill.ico"));
        CaptionBar.Follow(this, Root, (FrameworkElement)owner.Content);
        Build();
        ModalWindow.Place(this, owner, 720, 640, true);
        Root.KeyboardAccelerators.Add(Escape());
        Closed += (_, _) =>
        {
            _owner.Activate();
            _closed.TrySetResult();
        };
    }

    /// <summary>Gets a task that completes when the window is closed.</summary>
    public Task Closure => _closed.Task;

    internal TextBox NameBox => _name;

    internal ListView PreviewList => _preview;

    internal Button ApplyButton => _apply;

    internal TextBlock ErrorText => _error;

    internal TextBlock SummaryText => _summary;

    /// <summary>Rebuilds the preview from the view-model, as <c>Enter</c> in the name box does.</summary>
    /// <returns>A task that completes when the list is up to date.</returns>
    internal async Task RefreshAsync()
    {
        _vm.NewName = _name.Text;
        await _vm.RefreshPreviewAsync();
        ShowError();
        _preview.Items.Clear();
        foreach (var row in RenamePreviewRows.Flatten(_vm.Preview))
            _preview.Items.Add(Row(row));
        _apply.IsEnabled = _vm.Error.Length == 0 && _vm.Preview.Count > 0 && !_vm.IsApplied;
    }

    /// <summary>Applies the rename, as the <c>Rename</c> button does.</summary>
    /// <returns>A task that completes when the rename is done or refused.</returns>
    internal async Task ApplyAsync()
    {
        _vm.NewName = _name.Text;
        _apply.IsEnabled = false;
        await _vm.ApplyAsync();
        ShowError();
        _summary.Text = _vm.Summary;
        _apply.IsEnabled = !_vm.IsApplied && _vm.Error.Length == 0;
    }

    private void ShowError()
    {
        _error.Text = _vm.Error;
        _error.Visibility = _vm.Error.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private KeyboardAccelerator Escape()
    {
        var accelerator = new KeyboardAccelerator { Key = VirtualKey.Escape };
        accelerator.Invoked += (_, e) =>
        {
            e.Handled = true;
            Close();
        };
        return accelerator;
    }

    private Microsoft.UI.Xaml.Media.Brush Brush(string key) => Tokens.Brush(Root, key);

    private void Build()
    {
        var body = new StackPanel { Spacing = 12, Margin = new Thickness(24, 20, 24, 8) };
        body.Children.Add(new TextBlock { Text = UiText.Format("rename.title", _vm.Target.Name), FontSize = 20, FontWeight = FontWeights.SemiBold, Foreground = Brush("SquillFgBrush") });
        body.Children.Add(new TextBlock { Text = UiText.Get("rename.dialog.newName"), Foreground = Brush("SquillFg2Brush") });
        _name.Text = _vm.NewName;
        _name.FontFamily = _mono;
        // Enter refreshes the preview and never applies a write.
        _name.KeyDown += (_, e) =>
        {
            if (e.Key == VirtualKey.Enter)
            {
                e.Handled = true;
                _ = RefreshAsync();
            }
        };
        body.Children.Add(_name);

        var database = new CheckBox { Content = UiText.Get("rename.scope.database"), IsChecked = _vm.RenameDatabaseObject };
        database.Click += (_, _) => _vm.RenameDatabaseObject = database.IsChecked == true;
        body.Children.Add(database);
        foreach (var scope in _vm.Scopes)
        {
            var box = new CheckBox { Content = scope.Name, IsChecked = scope.IsEnabled };
            box.Click += (_, _) => scope.IsEnabled = box.IsChecked == true;
            body.Children.Add(box);
        }

        _error.Foreground = Brush("SquillDangerBrush");
        _error.Visibility = Visibility.Collapsed;
        body.Children.Add(_error);
        body.Children.Add(new TextBlock { Text = UiText.Get("rename.dialog.preview"), Foreground = Brush("SquillFg3Brush"), FontSize = 12 });

        _apply.Content = UiText.Get("rename.dialog.apply");
        _apply.Style = (Style)Application.Current.Resources["PrimaryButtonStyle"];
        _apply.IsEnabled = false;
        _apply.Click += (_, _) => _ = ApplyAsync();
        _close.Content = UiText.Get("rename.dialog.close");
        _close.Click += (_, _) => Close();
        _summary.Foreground = Brush("SquillFg2Brush");
        var footer = new Grid { Padding = new Thickness(24, 12, 24, 16), ColumnSpacing = 8, ColumnDefinitions = { new ColumnDefinition(), new ColumnDefinition { Width = GridLength.Auto }, new ColumnDefinition { Width = GridLength.Auto } } };
        footer.Children.Add(_summary);
        Grid.SetColumn(_apply, 1);
        Grid.SetColumn(_close, 2);
        footer.Children.Add(_apply);
        footer.Children.Add(_close);

        _preview.Margin = new Thickness(24, 0, 24, 0);
        _preview.Background = Brush("SquillBgRaisedBrush");
        Root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Root.RowDefinitions.Add(new RowDefinition());
        Root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Root.Children.Add(body);
        Grid.SetRow(_preview, 1);
        Root.Children.Add(_preview);
        Grid.SetRow(footer, 2);
        Root.Children.Add(footer);
        Root.Loaded += (_, _) => _name.Focus(FocusState.Programmatic);
    }

    private TextBlock Row(RenamePreviewRow row)
    {
        var block = new TextBlock { Text = row.Text, TextWrapping = TextWrapping.Wrap, FontSize = 12, FontFamily = _mono, Foreground = Brush("SquillFgBrush") };
        switch (row.Kind)
        {
            case RenamePreviewRowKind.Header:
                block.FontFamily = Microsoft.UI.Xaml.Media.FontFamily.XamlAutoFontFamily;
                block.FontSize = 13;
                block.FontWeight = FontWeights.SemiBold;
                break;
            case RenamePreviewRowKind.Line:
                block.Foreground = Brush("SquillFg3Brush");
                break;
            case RenamePreviewRowKind.Before:
                block.Foreground = Brush("SquillFg2Brush");
                break;
            case RenamePreviewRowKind.Skipped:
                block.Foreground = Brush("SquillDangerBrush");
                break;
        }

        return block;
    }
}
