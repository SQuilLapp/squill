using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Squill.Presentation.Localization;
using Squill.Presentation.Restore;

namespace Squill.App.Avalonia.Views;

/// <summary>The restore dialog: backup file, target connection, method and a log, drawn from <see cref="RestoreDialogViewModel"/>.</summary>
internal sealed class RestoreWindow : Window
{
    private readonly RestoreDialogViewModel _vm;
    private readonly ComboBox _method = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly TextBlock _notice = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBox _file = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly TextBox _log = new() { IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.NoWrap, MinHeight = 120, Classes = { "mono" } };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Button _start = new() { Content = UiText.Get("restore.start"), Classes = { "primary" } };
    private readonly Button _cancel = new();
    private bool _syncing;

    /// <summary>Creates the window.</summary>
    /// <param name="vm">The dialog to draw.</param>
    public RestoreWindow(RestoreDialogViewModel vm)
    {
        _vm = vm;
        Title = vm.Title;
        Width = 640;
        Height = 560;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        this.Paint(BackgroundProperty, "SquillBgBaseBrush");

        foreach (var m in vm.Methods)
            _method.Items.Add(m.Label);
        _method.SelectedIndex = 0;
        _method.SelectionChanged += (_, _) =>
        {
            if (!_syncing && _method.SelectedIndex >= 0)
                vm.MethodIndex = _method.SelectedIndex;
        };
        global::Avalonia.Automation.AutomationProperties.SetName(_method, UiText.Get("restore.title"));

        _file.TextChanged += (_, _) =>
        {
            if (!_syncing)
                vm.FilePath = _file.Text ?? "";
        };
        global::Avalonia.Automation.AutomationProperties.SetName(_file, UiText.Get("restore.file"));
        var browse = new Button { Content = UiText.Get("dump.browse") };
        browse.Click += (_, _) => vm.BrowseCommand.Execute(null);
        var fileRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8 };
        fileRow.Children.Add(_file);
        Grid.SetColumn(browse, 1);
        fileRow.Children.Add(browse);

        _start.Click += (_, _) => _ = vm.StartAsync();
        _cancel.Click += (_, _) => vm.Cancel();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { _start, _cancel } };

        var top = new StackPanel { Spacing = 8 };
        top.Children.Add(Caption("restore.target"));
        top.Children.Add(new TextBlock { Text = vm.Target, FontWeight = FontWeight.SemiBold });
        top.Children.Add(Caption("dump.method"));
        top.Children.Add(_method);
        top.Children.Add(_notice);
        top.Children.Add(Caption("restore.file"));
        top.Children.Add(fileRow);

        var grid = new Grid { Margin = new Thickness(16), RowDefinitions = new RowDefinitions("Auto,*,Auto,Auto"), RowSpacing = 8 };
        grid.Children.Add(top);
        Grid.SetRow(_log, 1);
        grid.Children.Add(_log);
        Grid.SetRow(_status, 2);
        grid.Children.Add(_status);
        Grid.SetRow(buttons, 3);
        grid.Children.Add(buttons);
        Content = grid;

        Refresh();
        vm.PropertyChanged += OnChanged;
        vm.CloseRequested += OnClose;
        Closed += (_, _) =>
        {
            vm.PropertyChanged -= OnChanged;
            vm.CloseRequested -= OnClose;
        };
    }

    /// <summary>Shows the window over another one.</summary>
    /// <param name="owner">The window that owns the dialog.</param>
    /// <param name="vm">The dialog to draw.</param>
    /// <returns>A task that completes when the window is closed.</returns>
    public static async Task ShowAsync(Window owner, RestoreDialogViewModel vm) => await new RestoreWindow(vm).ShowDialog(owner);

    private static TextBlock Caption(string key) => new TextBlock { Text = UiText.Get(key) }.Paint(TextBlock.ForegroundProperty, "SquillFg2Brush");

    private void OnClose(RestoreDialogViewModel _) => Close();

    private void OnChanged(object? sender, PropertyChangedEventArgs e) => Refresh();

    private void Refresh()
    {
        _syncing = true;
        try
        {
            _method.SelectedIndex = _vm.MethodIndex;
            _method.IsEnabled = !_vm.IsRunning;
            _notice.Text = _vm.Notice;
            _notice.IsVisible = _vm.Notice.Length > 0;
            if (_file.Text != _vm.FilePath)
                _file.Text = _vm.FilePath;
            _file.IsEnabled = !_vm.IsRunning;
            _log.Text = _vm.Log;
            _status.Text = _vm.Status;
            _start.IsEnabled = _vm.StartCommand.CanExecute(null);
            _cancel.Content = UiText.Get(_vm.IsRunning ? "dump.cancel" : "dump.close");
        }
        finally
        {
            _syncing = false;
        }
    }
}
