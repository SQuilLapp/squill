using System.ComponentModel;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Squill.Presentation.Localization;
using Squill.Presentation.Restore;
using Windows.System;

namespace Squill.App.WinUI.Views;

/// <summary>The restore dialog in its own modal window: backup file, target connection, method and a log, drawn from <see cref="RestoreDialogViewModel"/>.</summary>
public sealed partial class RestoreWindow : Window
{
    private readonly Window _owner;
    private readonly RestoreDialogViewModel _vm;
    private readonly TaskCompletionSource _closed = new();
    private readonly ComboBox _method = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly TextBlock _notice = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBox _file = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly TextBox _log = new() { IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.NoWrap, Height = 150 };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Button _start = new() { Height = 30, MinHeight = 30, Content = UiText.Get("restore.start") };
    private readonly Button _cancel = new() { Height = 30, MinHeight = 30 };
    private bool _syncing;

    /// <summary>Creates the window and places it over the main window.</summary>
    /// <param name="owner">The main window; it stays disabled while this window is open.</param>
    /// <param name="vm">The dialog to draw.</param>
    public RestoreWindow(Window owner, RestoreDialogViewModel vm)
    {
        InitializeComponent();
        _owner = owner;
        _vm = vm;
        Title = vm.Title;
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "squill.ico"));
        CaptionBar.Follow(this, Root, (FrameworkElement)owner.Content);
        Build();
        ModalWindow.Place(this, owner, 680, 560, true);
        Root.KeyboardAccelerators.Add(Escape());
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

    private KeyboardAccelerator Escape()
    {
        var accelerator = new KeyboardAccelerator { Key = VirtualKey.Escape };
        accelerator.Invoked += (_, e) =>
        {
            e.Handled = true;
            _vm.Cancel();
        };
        return accelerator;
    }

    private Microsoft.UI.Xaml.Media.Brush Brush(string key) => Tokens.Brush(Root, key);

    private TextBlock Heading(string text, double size)
    {
        var block = new TextBlock { Text = text, FontWeight = FontWeights.SemiBold };
        if (size > 0)
            block.FontSize = size;
        block.Foreground = Brush("SquillFgBrush");
        return block;
    }

    private TextBlock Caption(string key) => new() { Text = UiText.Get(key), Foreground = Brush("SquillFg2Brush") };

    private void Build()
    {
        var body = new StackPanel { Spacing = 8, Margin = new Thickness(24, 20, 24, 8) };
        body.Children.Add(Heading(_vm.Title, 20));
        body.Children.Add(Caption("restore.target"));
        body.Children.Add(Heading(_vm.Target, 0));
        foreach (var m in _vm.Methods)
            _method.Items.Add(m.Label);
        _method.SelectedIndex = 0;
        _method.SelectionChanged += (_, _) =>
        {
            if (!_syncing && _method.SelectedIndex >= 0)
                _vm.MethodIndex = _method.SelectedIndex;
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_method, UiText.Get("restore.title"));
        body.Children.Add(Caption("dump.method"));
        body.Children.Add(_method);
        _notice.Foreground = Brush("SquillFg2Brush");
        body.Children.Add(_notice);

        body.Children.Add(Caption("restore.file"));
        _file.TextChanged += (_, _) =>
        {
            if (!_syncing)
                _vm.FilePath = _file.Text;
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_file, UiText.Get("restore.file"));
        var browse = new Button { Content = UiText.Get("dump.browse") };
        browse.Click += (_, _) => _vm.BrowseCommand.Execute(null);
        var fileRow = new Grid { ColumnSpacing = 8, ColumnDefinitions = { new ColumnDefinition(), new ColumnDefinition { Width = GridLength.Auto } } };
        fileRow.Children.Add(_file);
        Grid.SetColumn(browse, 1);
        fileRow.Children.Add(browse);
        body.Children.Add(fileRow);

        _log.FontFamily = (Microsoft.UI.Xaml.Media.FontFamily)Application.Current.Resources["SquillFontMono"];
        _log.Margin = new Thickness(24, 0, 24, 0);
        _status.Foreground = Brush("SquillFg2Brush");
        _start.Style = (Style)Application.Current.Resources["PrimaryButtonStyle"];
        _start.Click += (_, _) => _ = _vm.StartAsync();
        _cancel.Click += (_, _) => _vm.Cancel();
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { _start, _cancel } };
        var footer = new StackPanel { Spacing = 8, Padding = new Thickness(24, 12, 24, 16), Children = { _status, actions } };

        Root.RowDefinitions.Add(new RowDefinition());
        Root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Root.Children.Add(new ScrollViewer { Content = body });
        Grid.SetRow(_log, 1);
        Root.Children.Add(_log);
        Grid.SetRow(footer, 2);
        Root.Children.Add(footer);
        Root.Loaded += (_, _) => _file.Focus(FocusState.Programmatic);
    }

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
            _notice.Visibility = _vm.Notice.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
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
