using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Squill.App.Avalonia.Services;
using Squill.Platform.Assistant;
using Squill.Presentation.Assistant;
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
    private AssistantSettingsViewModel? _assistant;
    private bool _loadingAssistant;
    private readonly List<AssistantPreset> _presets = [.. AssistantSettingsViewModel.Presets];
    private TaskCompletionSource<Squill.Presentation.Keymap.KeyGesture?>? _capture;

    /// <summary>Creates the window.</summary>
    public SettingsWindow()
    {
        InitializeComponent();
        KeywordCaseBox.ItemsSource = Enum.GetValues<KeywordCase>();
        ScriptPolicyBox.ItemsSource = Enum.GetValues<Squill.Platform.Settings.ScriptRunPolicy>();
        AddHandler(KeyDownEvent, OnCaptureKeyDown, RoutingStrategies.Tunnel);
        AssistantProviderBox.ItemsSource = _presets.Select(p => p.Name).ToList();
        AssistantBaseUrl.PlaceholderText = UiText.Get("assistant.settings.baseUrlHint");
    }

    /// <summary>Gets or sets the AI assistant page's view-model; <see langword="null"/> leaves the page disabled.</summary>
    public AssistantSettingsViewModel? Assistant
    {
        get => _assistant;
        set
        {
            _assistant = value;
            PageAssistant.IsEnabled = value is not null;
            if (value is not null)
                _ = LoadAssistantAsync();
        }
    }

    /// <summary>Switches to the AI assistant page.</summary>
    public void ShowAssistantPage() => NavAssistant.IsChecked = true;

    private async Task LoadAssistantAsync()
    {
        if (_assistant is null)
            return;
        await _assistant.LoadAsync();
        ShowAssistant();
    }

    private void ShowAssistant()
    {
        if (_assistant is null)
            return;
        var s = _assistant.Settings;
        _loadingAssistant = true;
        AssistantStatus.Text = _assistant.StatusText;
        AssistantToggle.Content = UiText.Get(s.Enabled ? "assistant.settings.turnOff" : "assistant.settings.turnOn");
        AssistantToggle.Classes.Set("primary", !s.Enabled);
        AssistantProviderBox.SelectedIndex = _presets.IndexOf(_assistant.SelectedPreset);
        AssistantBaseUrl.Text = s.BaseUrl;
        AssistantModel.Text = s.Model;
        AssistantCliCommand.Text = s.CliCommand;
        AssistantCliArguments.Text = s.CliArguments;
        AssistantCliTimeout.Value = s.CliTimeoutSeconds;
        AssistantSampleRows.IsChecked = s.SendSampleRows;
        AssistantMaxTables.Value = s.MaxSchemaTables;
        _loadingAssistant = false;
        AssistantError.Text = _assistant.ErrorText;
        AssistantError.IsVisible = _assistant.ErrorText.Length > 0;
        AssistantKeyRow.IsVisible = !s.IsLocal && !_assistant.IsCli;
        AssistantBaseUrlRow.IsVisible = !_assistant.IsCli;
        AssistantCliRows.IsVisible = _assistant.IsCli;
        AssistantCliStatus.Text = _assistant.CommandStatusText;
        AssistantCliNotice.IsVisible = _assistant.IsCli;
        AssistantThirdParty.Text = _assistant.ThirdPartyText;
        AssistantToolsWarning.Text = _assistant.ToolsWarningText;
        AssistantToolsWarning.IsVisible = _assistant.ToolsWarningText.Length > 0;
        AssistantKeyState.Text = UiText.Get(_assistant.HasKey ? "assistant.settings.keyStored" : "assistant.settings.keyNone");
        AssistantKeyClear.IsEnabled = _assistant.HasKey;
        AssistantTestResult.Text = _assistant.TestResult;
        AssistantTestButton.IsEnabled = s.Enabled;
    }

    private async Task SaveAssistantAsync()
    {
        if (_loadingAssistant || _assistant is null)
            return;
        var baseUrl = (AssistantBaseUrl.Text ?? "").Trim();
        var model = (AssistantModel.Text ?? "").Trim();
        var rows = AssistantSampleRows.IsChecked == true;
        var tables = (int)(AssistantMaxTables.Value ?? 0);
        var command = (AssistantCliCommand.Text ?? "").Trim();
        var arguments = (AssistantCliArguments.Text ?? "").Trim();
        var seconds = (int)(AssistantCliTimeout.Value ?? 120);
        // A hidden row keeps the stored value: only the rows of the current provider are read.
        await _assistant.UpdateAsync(s => (_assistant.IsCli ? s with { CliCommand = command, CliArguments = arguments, CliTimeoutSeconds = seconds } : s with { BaseUrl = baseUrl }) with { Model = model, SendSampleRows = rows, MaxSchemaTables = tables });
        ShowAssistant();
    }

    private async void OnAssistantChanged(object? sender, RoutedEventArgs e) => await SaveAssistantAsync();

    private async void OnAssistantSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        // "Custom" keeps the current values: leave it selected instead of snapping back to the matching preset.
        if (_loadingAssistant || _assistant is null || AssistantProviderBox.SelectedIndex < 0 || _presets[AssistantProviderBox.SelectedIndex].IsCustom)
            return;
        await _assistant.ApplyPresetAsync(_presets[AssistantProviderBox.SelectedIndex]);
        ShowAssistant();
    }

    private async void OnAssistantDetect(object? sender, RoutedEventArgs e)
    {
        if (_assistant is null)
            return;
        await _assistant.DetectCommandAsync();
        ShowAssistant();
    }

    private async void OnAssistantNumberChanged(object? sender, NumericUpDownValueChangedEventArgs e) => await SaveAssistantAsync();

    private async void OnAssistantToggle(object? sender, RoutedEventArgs e)
    {
        if (_assistant is null)
            return;
        if (_assistant.IsEnabled)
            await _assistant.TurnOffAsync();
        else
        {
            await SaveAssistantAsync();
            await _assistant.TurnOnAsync(ConfirmConsentAsync);
        }

        ShowAssistant();
    }

    private async ValueTask<bool> ConfirmConsentAsync(string title, string body) => await AssistantConsentWindow.ShowAsync(this, title, body);

    private async void OnAssistantKeySave(object? sender, RoutedEventArgs e)
    {
        if (_assistant is null)
            return;
        await _assistant.SetKeyAsync(AssistantKey.Text ?? "");
        AssistantKey.Text = "";
        ShowAssistant();
    }

    private async void OnAssistantKeyClear(object? sender, RoutedEventArgs e)
    {
        if (_assistant is null)
            return;
        await _assistant.SetKeyAsync("");
        ShowAssistant();
    }

    // The test goes through the same preview as a real request: nothing is sent unless the user presses Send.
    private async void OnAssistantTest(object? sender, RoutedEventArgs e)
    {
        if (_assistant is null)
            return;
        await SaveAssistantAsync();
        var preview = _assistant.PrepareTest();
        if (await AssistantPreviewWindow.ShowAsync(this, preview))
        {
            AssistantTestResult.Text = "...";
            await _assistant.SendTestAsync(preview);
        }

        ShowAssistant();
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
        DataContext = null;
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
        PageAssistant.IsVisible = nav == NavAssistant;
        PageAdvanced.IsVisible = nav == NavAdvanced;
    }

    private void OnThemeChecked(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not SettingsViewModel settings || sender is not RadioButton { IsChecked: true } card)
            return;
        settings.Theme = card == ThemeLight ? ThemeMode.Light : card == ThemeDark ? ThemeMode.Dark : ThemeMode.System;
    }

    private SettingsViewModel? _themeSource;
    private List<ThemeEntry> _usableThemes = [];
    private bool _loadingThemes;

    /// <inheritdoc />
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_themeSource is { } old)
            old.ThemeChanged -= OnThemeApplied;
        _themeSource = DataContext as SettingsViewModel;
        if (_themeSource is not null)
            _themeSource.ThemeChanged += OnThemeApplied;
        BuildCustomThemes();
    }

    private void OnThemeApplied(object? sender, EventArgs e) => BuildCustomThemes();

    // Index 0 is "Default" (no custom theme); invalid files are left out, they cannot be applied.
    private void BuildCustomThemes()
    {
        if (_themeSource is not { } settings)
            return;
        _loadingThemes = true;
        _usableThemes = settings.ThemeOptions.Where(o => o.Result.Theme is not null).ToList();
        CustomThemeBox.ItemsSource = new[] { UiText.Get("settings.theme.default") }.Concat(_usableThemes.Select(o => o.Name)).ToList();
        CustomThemeBox.SelectedIndex = _usableThemes.FindIndex(o => o.Name == settings.CustomTheme) + 1;
        _loadingThemes = false;
        OpenThemesButton.IsVisible = settings.ThemesDirectory is not null;
        var warnings = _usableThemes.FirstOrDefault(o => o.Name == settings.CustomTheme)?.Result.Warnings ?? [];
        var note = settings.ThemeImportError ?? string.Join(" ", warnings);
        ThemeNote.Text = note;
        ThemeNote.IsVisible = note.Length > 0;
        ThemeChips.Children.Clear();
        foreach (var key in new[] { "SquillBgSurfaceBrush", "SquillFgBrush", "SquillAccentBrush", "SquillSuccessBrush", "SquillWarningBrush", "SquillDangerBrush" })
        {
            var chip = new Border { Width = 28, Height = 14, CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1) };
            chip.Bind(Border.BackgroundProperty, this.GetResourceObservable(key));
            chip.Bind(Border.BorderBrushProperty, this.GetResourceObservable("SquillBorderBrush"));
            ThemeChips.Children.Add(chip);
        }
    }

    private void OnCustomThemeChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (!_loadingThemes && _themeSource is { } settings && CustomThemeBox.SelectedIndex >= 0)
            settings.CustomTheme = CustomThemeBox.SelectedIndex == 0 ? null : _usableThemes[CustomThemeBox.SelectedIndex - 1].Name;
    }

    private async void OnImportTheme(object? sender, RoutedEventArgs e)
    {
        if (_themeSource is not { } settings)
            return;
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { AllowMultiple = false, FileTypeFilter = [new FilePickerFileType("JSON") { Patterns = ["*.json"] }] });
        if (files.Count == 0 || files[0].TryGetLocalPath() is not { } path)
            return;
        await settings.ImportThemeAsync(path, CancellationToken.None);
        BuildCustomThemes();
    }

    private async void OnOpenThemesFolder(object? sender, RoutedEventArgs e)
    {
        if (_themeSource?.ThemesDirectory is not { } folder)
            return;
        Directory.CreateDirectory(folder);
        await Launcher.LaunchDirectoryInfoAsync(new DirectoryInfo(folder));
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
