using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Squill.Presentation.Dump;
using Squill.Presentation.Localization;

namespace Squill.App.Avalonia.Views;

/// <summary>The dump and export DDL dialog: method, tables, options, file and a log, drawn from <see cref="DumpDialogViewModel"/>.</summary>
internal sealed class DumpWindow : Window
{
    private readonly DumpDialogViewModel _vm;
    private readonly ComboBox _method = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly TextBlock _notice = new() { TextWrapping = TextWrapping.Wrap };
    private readonly StackPanel _options = new() { Spacing = 6 };
    private readonly CheckBox _custom = new() { Content = UiText.Get("dump.customFormat") };
    private readonly TextBox _file = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly TextBox _log = new() { IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.NoWrap, MinHeight = 120, Classes = { "mono" } };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Button _start = new() { Content = UiText.Get("dump.start"), Classes = { "primary" } };
    private readonly Button _cancel = new();
    private bool _syncing;

    /// <summary>Creates the window.</summary>
    /// <param name="vm">The dialog to draw.</param>
    public DumpWindow(DumpDialogViewModel vm)
    {
        _vm = vm;
        Title = vm.Title;
        Width = 640;
        Height = 720;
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
        global::Avalonia.Automation.AutomationProperties.SetName(_method, UiText.Get("dump.method"));

        var tables = new StackPanel { Spacing = 2 };
        foreach (var item in vm.Tables)
        {
            // A TextBlock keeps the underscores of table names: a string content would take "_" for an access key.
            var box = new CheckBox { Content = new TextBlock { Text = item.Display }, IsChecked = item.IsSelected };
            global::Avalonia.Automation.AutomationProperties.SetName(box, item.Display);
            box.IsCheckedChanged += (_, _) => item.IsSelected = box.IsChecked == true;
            tables.Children.Add(box);
        }

        _options.Children.Add(Caption("dump.tables"));
        _options.Children.Add(new Border { MaxHeight = 150, Child = new ScrollViewer { Content = tables } });
        _options.Children.Add(Bind("dump.includeData", vm.IncludeData, v => vm.IncludeData = v, !vm.DdlOnly));
        _options.Children.Add(Bind("dump.includeViews", vm.IncludeViews, v => vm.IncludeViews = v, true));
        _options.Children.Add(Bind("dump.includeRoutines", vm.IncludeRoutines, v => vm.IncludeRoutines = v, true));
        _options.Children.Add(Bind("dump.dropIfExists", vm.DropIfExists, v => vm.DropIfExists = v, true));
        _custom.IsChecked = vm.CustomFormat;
        _custom.IsCheckedChanged += (_, _) => vm.CustomFormat = _custom.IsChecked == true;

        _file.TextChanged += (_, _) =>
        {
            if (!_syncing)
                vm.FilePath = _file.Text ?? "";
        };
        global::Avalonia.Automation.AutomationProperties.SetName(_file, UiText.Get("dump.file"));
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
        top.Children.Add(new TextBlock { Text = vm.ConnectionName, FontWeight = FontWeight.SemiBold });
        if (vm.Methods.Count > 1)
        {
            top.Children.Add(Caption("dump.method"));
            top.Children.Add(_method);
        }

        top.Children.Add(_notice);
        top.Children.Add(_options);
        top.Children.Add(_custom);
        top.Children.Add(Caption("dump.file"));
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
    public static async Task ShowAsync(Window owner, DumpDialogViewModel vm) => await new DumpWindow(vm).ShowDialog(owner);

    private static TextBlock Caption(string key) => new TextBlock { Text = UiText.Get(key) }.Paint(TextBlock.ForegroundProperty, "SquillFg2Brush");

    private static CheckBox Bind(string key, bool value, Action<bool> set, bool visible)
    {
        var box = new CheckBox { Content = UiText.Get(key), IsChecked = value, IsVisible = visible };
        box.IsCheckedChanged += (_, _) => set(box.IsChecked == true);
        return box;
    }

    private void OnClose(DumpDialogViewModel _) => Close();

    private void OnChanged(object? sender, PropertyChangedEventArgs e) => Refresh();

    private void Refresh()
    {
        _syncing = true;
        try
        {
            for (var i = 0; i < _vm.Methods.Count && i < _method.Items.Count; i++)
                if (!Equals(_method.Items[i], _vm.Methods[i].Label))
                    _method.Items[i] = _vm.Methods[i].Label;
            _method.SelectedIndex = _vm.MethodIndex;
            _method.IsEnabled = !_vm.IsRunning;
            _notice.Text = _vm.Notice;
            _notice.IsVisible = _vm.Notice.Length > 0;
            _options.IsVisible = _vm.ShowsGeneratedOptions;
            _custom.IsVisible = _vm.ShowsFormat;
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
