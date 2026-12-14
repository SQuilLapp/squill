using System.ComponentModel;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Squill.Presentation.Dump;
using Squill.Presentation.Localization;
using Windows.System;

namespace Squill.App.WinUI.Views;

/// <summary>The dump and export DDL dialog in its own modal window: method, tables, options, file and a log, drawn from <see cref="DumpDialogViewModel"/>.</summary>
public sealed partial class DumpWindow : Window
{
    private readonly Window _owner;
    private readonly DumpDialogViewModel _vm;
    private readonly TaskCompletionSource _closed = new();
    private readonly ComboBox _method = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly TextBlock _notice = new() { TextWrapping = TextWrapping.Wrap };
    private readonly StackPanel _options = new() { Spacing = 6 };
    private readonly CheckBox _custom = new() { Content = UiText.Get("dump.customFormat") };
    private readonly TextBox _file = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly TextBox _log = new() { IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.NoWrap, Height = 150 };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Button _start = new() { Height = 30, MinHeight = 30, Content = UiText.Get("dump.start") };
    private readonly Button _cancel = new() { Height = 30, MinHeight = 30 };
    private bool _syncing;

    /// <summary>Creates the window and places it over the main window.</summary>
    /// <param name="owner">The main window; it stays disabled while this window is open.</param>
    /// <param name="vm">The dialog to draw.</param>
    public DumpWindow(Window owner, DumpDialogViewModel vm)
    {
        InitializeComponent();
        _owner = owner;
        _vm = vm;
        JobWindowParts.Begin(this, owner, Root, vm.Title);
        Build();
        JobWindowParts.Finish(this, owner, Root, 720, _vm.Cancel);
        Refresh();
        _vm.PropertyChanged += OnChanged;
        _vm.CloseRequested += OnClose;
        Closed += (_, _) =>
        {
            _vm.PropertyChanged -= OnChanged;
            _vm.CloseRequested -= OnClose;
            _owner.Activate();
            _closed.TrySetResult();
        };
    }

    /// <summary>Gets a task that completes when the window is closed.</summary>
    public Task Closure => _closed.Task;

    private Microsoft.UI.Xaml.Media.Brush Brush(string key) => Tokens.Brush(Root, key);

    private TextBlock Heading(string text, double size) => JobWindowParts.Heading(Root, text, size);

    private TextBlock Caption(string key) => JobWindowParts.Caption(Root, key);

    private static CheckBox Check(string key, bool value, Action<bool> set, bool visible)
    {
        var box = new CheckBox { Content = UiText.Get(key), IsChecked = value, Visibility = visible ? Visibility.Visible : Visibility.Collapsed };
        box.Click += (_, _) => set(box.IsChecked == true);
        return box;
    }

    private void Build()
    {
        var body = new StackPanel { Spacing = 8, Margin = new Thickness(24, 20, 24, 8) };
        body.Children.Add(Heading(_vm.Title, 20));
        body.Children.Add(Heading(_vm.ConnectionName, 0));
        foreach (var m in _vm.Methods)
            _method.Items.Add(m.Label);
        _method.SelectedIndex = 0;
        _method.SelectionChanged += (_, _) =>
        {
            if (!_syncing && _method.SelectedIndex >= 0)
                _vm.MethodIndex = _method.SelectedIndex;
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_method, UiText.Get("dump.method"));
        if (_vm.Methods.Count > 1)
        {
            body.Children.Add(Caption("dump.method"));
            body.Children.Add(_method);
        }

        _notice.Foreground = Brush("SquillFg2Brush");
        body.Children.Add(_notice);

        var tables = new StackPanel { Spacing = 2 };
        foreach (var item in _vm.Tables)
        {
            var box = new CheckBox { Content = item.Display, IsChecked = item.IsSelected };
            box.Click += (_, _) => item.IsSelected = box.IsChecked == true;
            tables.Children.Add(box);
        }

        _options.Children.Add(Caption("dump.tables"));
        _options.Children.Add(new ScrollViewer { MaxHeight = 150, Content = tables });
        _options.Children.Add(Check("dump.includeData", _vm.IncludeData, v => _vm.IncludeData = v, !_vm.DdlOnly));
        _options.Children.Add(Check("dump.includeViews", _vm.IncludeViews, v => _vm.IncludeViews = v, true));
        _options.Children.Add(Check("dump.includeRoutines", _vm.IncludeRoutines, v => _vm.IncludeRoutines = v, true));
        _options.Children.Add(Check("dump.dropIfExists", _vm.DropIfExists, v => _vm.DropIfExists = v, true));
        body.Children.Add(_options);
        _custom.IsChecked = _vm.CustomFormat;
        _custom.Click += (_, _) => _vm.CustomFormat = _custom.IsChecked == true;
        body.Children.Add(_custom);

        body.Children.Add(Caption("dump.file"));
        _file.TextChanged += (_, _) =>
        {
            if (!_syncing)
                _vm.FilePath = _file.Text;
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_file, UiText.Get("dump.file"));
        body.Children.Add(JobWindowParts.FileRow(_file, () => _vm.BrowseCommand.Execute(null)));

        JobWindowParts.Footer(Root, body, _file, _log, _status, _start, _cancel, () => _ = _vm.StartAsync(), _vm.Cancel);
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
            _notice.Visibility = _vm.Notice.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            _options.Visibility = _vm.ShowsGeneratedOptions ? Visibility.Visible : Visibility.Collapsed;
            _custom.Visibility = _vm.ShowsFormat ? Visibility.Visible : Visibility.Collapsed;
            JobWindowParts.Sync(_file, _log, _status, _start, _cancel, _vm.FilePath, _vm.Log, _vm.Status, _vm.StartCommand.CanExecute(null), _vm.IsRunning);
        }
        finally
        {
            _syncing = false;
        }
    }
}
