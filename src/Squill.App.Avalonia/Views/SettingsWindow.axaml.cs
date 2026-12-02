using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Squill.App.Avalonia.Services;
using Squill.Presentation.Keymap;
using Squill.Presentation.Localization;
using Squill.Core;
using Squill.Platform.Settings;
using Squill.Presentation.Settings;
using Squill.Presentation.Updates;

namespace Squill.App.Avalonia.Views;

/// <summary>The preferences window; every edit is applied and saved immediately by the view-model.</summary>
public sealed partial class SettingsWindow : Window
{
    private string? _dataDirectory;
    private UpdateViewModel? _updates;
    private KeymapViewModel? _keymap;
    private TaskCompletionSource<Squill.Presentation.Keymap.KeyGesture?>? _capture;

    /// <summary>Creates the window.</summary>
    public SettingsWindow()
    {
        InitializeComponent();
        KeywordCaseBox.ItemsSource = Enum.GetValues<KeywordCase>();
        ScriptPolicyBox.ItemsSource = Enum.GetValues<Squill.Platform.Settings.ScriptRunPolicy>();
        AddHandler(KeyDownEvent, OnCaptureKeyDown, RoutingStrategies.Tunnel);
    }

    /// <summary>Gets or sets the keyboard shortcuts page's view-model; <see langword="null"/> leaves the page empty.</summary>
    public KeymapViewModel? Keymap
    {
        get => _keymap;
        set
        {
            _keymap = value;
            if (value is null)
                return;
            value.CaptureGesture = CaptureAsync;
            value.Refresh();
            BuildKeymapRows();
        }
    }

    /// <summary>Gets or sets the data directory shown on the Advanced page and opened by its button.</summary>
    public string? DataDirectory
    {
        get => _dataDirectory;
        set
        {
            _dataDirectory = value;
            DataFolderPath.Text = value;
            OpenDataFolderButton.IsEnabled = value is not null;
        }
    }

    /// <summary>Gets or sets the update flow behind the status line and the check button.</summary>
    public UpdateViewModel? Updates
    {
        get => _updates;
        set
        {
            if (_updates is { } old)
                old.PropertyChanged -= OnUpdatesChanged;
            _updates = value;
            if (value is not null)
                value.PropertyChanged += OnUpdatesChanged;
            RefreshUpdateStatus();
        }
    }

    /// <inheritdoc />
    protected override void OnClosed(EventArgs e)
    {
        Updates = null;
        base.OnClosed(e);
    }

    private void OnUpdatesChanged(object? sender, PropertyChangedEventArgs e) => RefreshUpdateStatus();

    private void RefreshUpdateStatus()
    {
        UpdateStatusText.Text = _updates?.StatusText;
        CheckNowButton.IsEnabled = _updates?.CanCheck ?? false;
    }

    private void OnCheckNow(object? sender, RoutedEventArgs e) => _updates?.CheckNowCommand.Execute(null);

    private void OnBack(object? sender, RoutedEventArgs e) => Close();

    private void OnNavChecked(object? sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton { IsChecked: true } nav)
            return;
        PageAppearance.IsVisible = nav == NavAppearance;
        PageEditor.IsVisible = nav == NavEditor;
        PageGrid.IsVisible = nav == NavGrid;
        PageKeymap.IsVisible = nav == NavKeymap;
        PageAdvanced.IsVisible = nav == NavAdvanced;
    }

    private void OnThemeChecked(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not SettingsViewModel settings || sender is not RadioButton { IsChecked: true } card)
            return;
        settings.Theme = card == ThemeLight ? ThemeMode.Light : card == ThemeDark ? ThemeMode.Dark : ThemeMode.System;
    }

    private async void OnOpenDataFolder(object? sender, RoutedEventArgs e)
    {
        if (_dataDirectory is null)
            return;
        Directory.CreateDirectory(_dataDirectory);
        await Launcher.LaunchDirectoryInfoAsync(new DirectoryInfo(_dataDirectory));
    }

    private Task<Squill.Presentation.Keymap.KeyGesture?> CaptureAsync(CancellationToken ct)
    {
        _capture?.TrySetResult(null);
        var source = _capture = new TaskCompletionSource<Squill.Presentation.Keymap.KeyGesture?>();
        ct.Register(() => source.TrySetResult(null));
        return source.Task;
    }

    // While a row records, every key goes to the capture: Esc cancels, a modifier alone keeps waiting, any other key is the new gesture.
    private void OnCaptureKeyDown(object? sender, KeyEventArgs e)
    {
        if (_capture is not { } capture)
            return;
        e.Handled = true;
        if (e.Key == Key.Escape)
            capture.TrySetResult(null);
        else if (KeymapInput.From(e) is { } gesture)
            capture.TrySetResult(gesture);
    }

    private void OnKeymapFilterChanged(object? sender, TextChangedEventArgs e)
    {
        if (_keymap is null)
            return;
        _keymap.Filter = KeymapFilter.Text ?? "";
        BuildKeymapRows();
    }

    private async void OnKeymapResetAll(object? sender, RoutedEventArgs e)
    {
        if (_keymap is null)
            return;
        await _keymap.ResetAllCommand.ExecuteAsync(null);
        KeymapReservedNote.IsVisible = false;
        BuildKeymapRows();
    }

    private void BuildKeymapRows()
    {
        KeymapRows.Children.Clear();
        if (_keymap is not { } keymap)
            return;
        foreach (var row in keymap.Rows)
        {
            var line = new Grid { MinHeight = 48, ColumnSpacing = 12, ColumnDefinitions = new ColumnDefinitions("*,190,110") };
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(new TextBlock { Text = row.Title });
            if (row.HasConflict)
            {
                var warning = new TextBlock { Text = UiText.Format("keymap.conflict", string.Join(", ", row.ConflictsWith)), FontSize = 12 };
                warning.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("SquillWarningBrush"));
                text.Children.Add(warning);
            }

            var record = new Button
            {
                Content = row.Shortcut,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                FontWeight = row.IsCustom ? FontWeight.SemiBold : FontWeight.Normal,
            };
            global::Avalonia.Automation.AutomationProperties.SetName(record, $"{row.Title}: {row.Shortcut}");
            record.Click += async (_, _) =>
            {
                record.Content = UiText.Get("keymap.recording");
                await keymap.RecordCommand.ExecuteAsync(row);
                _capture = null;
                KeymapReservedNote.IsVisible = keymap.ReservedRejected;
                BuildKeymapRows();
            };
            var reset = new Button { Content = UiText.Get("keymap.reset"), VerticalAlignment = VerticalAlignment.Center, IsVisible = row.IsCustom };
            reset.Click += async (_, _) =>
            {
                await keymap.ResetCommand.ExecuteAsync(row);
                BuildKeymapRows();
            };
            Grid.SetColumn(record, 1);
            Grid.SetColumn(reset, 2);
            line.Children.Add(text);
            line.Children.Add(record);
            line.Children.Add(reset);
            KeymapRows.Children.Add(line);
        }
    }
}
