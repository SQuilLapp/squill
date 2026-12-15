using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Squill.App.WinUI.Services;
using Squill.Core;
using Squill.Platform.Assistant;
using Squill.Presentation.Assistant;
using Squill.Platform.Settings;
using Squill.Presentation.Keymap;
using Squill.Presentation.Localization;
using Squill.Presentation.Settings;
using Squill.Presentation.Updates;
using Windows.System;

namespace Squill.App.WinUI.Views;

/// <summary>Window, modal to the main window, that edits the preferences; every change is applied to <see cref="SettingsViewModel"/> at once.</summary>
public sealed partial class SettingsWindow : Window
{
    private const int LogicalWidth = 1100;
    private const int LogicalHeight = 720;

    private readonly Window _owner;
    private readonly SettingsViewModel _settings;
    private readonly string _dataDirectory;
    private readonly UpdateViewModel _updates;
    private readonly KeymapViewModel _keymap;
    private readonly AssistantSettingsViewModel _assistant;
    private TaskCompletionSource<KeyGesture?>? _capture;
    private readonly List<AssistantPreset> _presets = [.. AssistantSettingsViewModel.Presets];
    private bool _loading;

    /// <summary>Creates the window bound to the settings.</summary>
    /// <param name="owner">The main window; it stays disabled while this window is open.</param>
    /// <param name="settings">The settings to show and edit.</param>
    /// <param name="dataDirectory">The directory holding profiles, settings and history, shown on the Advanced page.</param>
    /// <param name="updates">The update flow behind the status line and the check button.</param>
    /// <param name="keymap">The keyboard shortcuts page's view-model.</param>
    /// <param name="assistant">The AI assistant page's view-model.</param>
    /// <param name="openOnAssistant">Whether the window starts on the AI assistant page.</param>
    public SettingsWindow(Window owner, SettingsViewModel settings, string dataDirectory, UpdateViewModel updates, KeymapViewModel keymap, AssistantSettingsViewModel assistant, bool openOnAssistant = false)
    {
        InitializeComponent();
        _owner = owner;
        _settings = settings;
        _dataDirectory = dataDirectory;
        _updates = updates;
        _keymap = keymap;
        _assistant = assistant;
        keymap.CaptureGesture = CaptureAsync;
        keymap.Refresh();
        KeymapFilter.PlaceholderText = UiText.Get("keymap.filter");
        BuildKeymapRows();
        Root.PreviewKeyDown += OnCapturePreviewKeyDown;
        CaptionBar.Follow(this, Root, ((FrameworkElement)owner.Content));
        Title = UiText.Get("settings.title");
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "squill.ico"));
        ToolTipService.SetToolTip(BackButton, UiText.Get("settings.back"));
        BuildNav();
        Root.ActualThemeChanged += (_, _) => BuildNav();
        foreach (var value in Enum.GetValues<KeywordCase>())
            KeywordCaseBox.Items.Add(value);
        foreach (var value in Enum.GetValues<Squill.Platform.Settings.ScriptRunPolicy>())
            ScriptPolicyBox.Items.Add(UiText.Get(PolicyKeys[(int)value]));
        foreach (var option in settings.LanguageOptions)
            LanguageBox.Items.Add(option.Label);
        foreach (var option in settings.FrequencyOptions)
            FrequencyBox.Items.Add(option.Label);
        foreach (var option in settings.ChannelOptions)
            ChannelBox.Items.Add(option.Label);

        foreach (var preset in _presets)
            AssistantProviderBox.Items.Add(preset.Name);
        AssistantBaseUrl.PlaceholderText = UiText.Get("assistant.settings.baseUrlHint");
        _ = LoadAssistantAsync();

        _loading = true;
        FontSizeBox.Value = settings.EditorFontSize;
        MaxRowsBox.Value = settings.MaxGridRows;
        KeywordCaseBox.SelectedItem = settings.FormatterKeywordCase;
        ScriptPolicyBox.SelectedIndex = (int)settings.ScriptErrorPolicy;
        LanguageBox.SelectedIndex = IndexOf(settings.Language);
        RestartNote.Visibility = Show(settings.RestartRequired);
        FrequencyBox.SelectedIndex = settings.FrequencyOptions.ToList().FindIndex(o => o.Value == settings.UpdateFrequency);
        ChannelBox.SelectedIndex = settings.ChannelOptions.ToList().FindIndex(o => o.Value == settings.UpdateChannel);
        NoDowngradeNote.Visibility = Show(settings.ShowNoDowngradeNote);
        Card(SettingsFormat.ThemeIndex(settings.Theme)).IsChecked = true;
        BuildCustomThemes();
        _loading = false;
        DataFolderPath.Text = dataDirectory;
        NavAppearance.IsChecked = true;
        if (openOnAssistant)
            ShowAssistantPage();

        ModalWindow.Place(this, owner, LogicalWidth, LogicalHeight, true);
        AutomationProperties.SetName(FrequencyBox, UiText.Get("settings.update.frequency"));
        AutomationProperties.SetName(ChannelBox, UiText.Get("settings.update.channel"));
        AutomationProperties.SetName(CheckNowButton, UiText.Get("update.button.checkNow"));
        updates.PropertyChanged += OnUpdatesChanged;
        RefreshUpdateStatus();
        settings.ThemeChanged += OnThemeApplied;
        Closed += (_, _) =>
        {
            settings.ThemeChanged -= OnThemeApplied;
            updates.PropertyChanged -= OnUpdatesChanged;
            _owner.Activate();
        };
    }

    private void OnUpdatesChanged(object? sender, PropertyChangedEventArgs e) => RefreshUpdateStatus();

    private void RefreshUpdateStatus()
    {
        UpdateStatusText.Text = _updates.StatusText;
        CheckNowButton.IsEnabled = _updates.CanCheck;
    }

    private void OnCheckNow(object sender, RoutedEventArgs e) => _updates.CheckNowCommand.Execute(null);

    private void OnFrequencyChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_loading && FrequencyBox.SelectedIndex >= 0)
            _settings.UpdateFrequency = _settings.FrequencyOptions[FrequencyBox.SelectedIndex].Value;
    }

    private void OnChannelChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || ChannelBox.SelectedIndex < 0)
            return;
        _settings.UpdateChannel = _settings.ChannelOptions[ChannelBox.SelectedIndex].Value;
        NoDowngradeNote.Visibility = Show(_settings.ShowNoDowngradeNote);
    }

    private RadioButton Card(int index) => index switch
    {
        1 => ThemeLight,
        2 => ThemeDark,
        _ => ThemeSystem,
    };

    // The icons and labels hold brushes of the theme they were built in, so they are built again when it changes.
    private void BuildNav()
    {
        BackButton.Content = Icons.Create("SquillIconArrowLeft", 16, Tokens.Brush(Root, "SquillFg2Brush"));
        Nav(NavAppearance, "SquillIconView", "settings.appearance");
        Nav(NavEditor, "SquillIconSnippets", "settings.editor");
        Nav(NavGrid, "SquillIconTable", "settings.grid");
        Nav(NavKeymap, "SquillIconKeyboard", "settings.keymap");
        Nav(NavAssistant, "SquillIconSparkle", "settings.assistant");
        Nav(NavAdvanced, "SquillIconSliders", "settings.advanced");
        AssistantCliIcon.Child = Icons.Create("SquillIconWarning", 16, Tokens.Brush(Root, "SquillWarningBrush"));
    }

    private void Nav(RadioButton item, string icon, string key) =>
        item.Content = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 12,
            Children =
            {
                Icons.Create(icon, 18, Tokens.Brush(Root, "SquillFg2Brush")),
                new TextBlock { Text = UiText.Get(key), Foreground = Tokens.Brush(Root, "SquillFgBrush"), VerticalAlignment = VerticalAlignment.Center },
            },
        };

    /// <summary>Switches to the AI assistant page.</summary>
    public void ShowAssistantPage() => NavAssistant.IsChecked = true;

    private async Task LoadAssistantAsync()
    {
        await _assistant.LoadAsync();
        ShowAssistant();
    }

    private void ShowAssistant()
    {
        var s = _assistant.Settings;
        _loading = true;
        AssistantStatus.Text = _assistant.StatusText;
        AssistantToggle.Content = UiText.Get(s.Enabled ? "assistant.settings.turnOff" : "assistant.settings.turnOn");
        AssistantToggle.Style = s.Enabled ? null : (Style)Application.Current.Resources["PrimaryButtonStyle"];
        AssistantProviderBox.SelectedIndex = _presets.IndexOf(_assistant.SelectedPreset);
        AssistantBaseUrl.Text = s.BaseUrl;
        AssistantModel.Text = s.Model;
        AssistantCliCommand.Text = s.CliCommand;
        AssistantCliArguments.Text = s.CliArguments;
        AssistantCliTimeout.Value = s.CliTimeoutSeconds;
        AssistantSampleRows.IsOn = s.SendSampleRows;
        AssistantMaxTables.Value = s.MaxSchemaTables;
        _loading = false;
        AssistantError.Text = _assistant.ErrorText;
        AssistantError.Visibility = Show(_assistant.ErrorText.Length > 0);
        AssistantKeyRow.Visibility = Show(!s.IsLocal && !_assistant.IsCli);
        AssistantBaseUrlRow.Visibility = Show(!_assistant.IsCli);
        AssistantCliRows.Visibility = Show(_assistant.IsCli);
        AssistantCliStatus.Text = _assistant.CommandStatusText;
        AssistantCliNotice.Visibility = Show(_assistant.IsCli);
        AssistantThirdParty.Text = _assistant.ThirdPartyText;
        AssistantToolsWarning.Text = _assistant.ToolsWarningText;
        AssistantToolsWarning.Visibility = Show(_assistant.ToolsWarningText.Length > 0);
        AssistantKeyState.Text = UiText.Get(_assistant.HasKey ? "assistant.settings.keyStored" : "assistant.settings.keyNone");
        AssistantKeyClear.IsEnabled = _assistant.HasKey;
        AssistantTestResult.Text = _assistant.TestResult;
        AssistantTestButton.IsEnabled = s.Enabled;
    }

    private async Task SaveAssistantAsync()
    {
        if (_loading)
            return;
        var baseUrl = AssistantBaseUrl.Text.Trim();
        var model = AssistantModel.Text.Trim();
        var rows = AssistantSampleRows.IsOn;
        var command = AssistantCliCommand.Text.Trim();
        var arguments = AssistantCliArguments.Text.Trim();
        // A hidden row keeps the stored value: only the rows of the current provider are read.
        await _assistant.UpdateAsync(s => (_assistant.IsCli ? s with { CliCommand = command, CliArguments = arguments } : s with { BaseUrl = baseUrl }) with { Model = model, SendSampleRows = rows });
        ShowAssistant();
    }

    private async void OnAssistantPresetChanged(object sender, SelectionChangedEventArgs e)
    {
        // "Custom" keeps the current values: leave it selected instead of snapping back to the matching preset.
        if (_loading || AssistantProviderBox.SelectedIndex < 0 || _presets[AssistantProviderBox.SelectedIndex].IsCustom)
            return;
        await _assistant.ApplyPresetAsync(_presets[AssistantProviderBox.SelectedIndex]);
        ShowAssistant();
    }

    private async void OnAssistantToggle(object sender, RoutedEventArgs e)
    {
        if (_assistant.IsEnabled)
            await _assistant.TurnOffAsync();
        else
        {
            await SaveAssistantAsync();
            await _assistant.TurnOnAsync(ConfirmConsentAsync);
        }

        ShowAssistant();
    }

    // The consent belongs to this window's XamlRoot: the main window may show its own dialog at the same time.
    private async ValueTask<bool> ConfirmConsentAsync(string title, string body)
    {
        var text = new TextBlock { Text = body, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
        var dialog = new ContentDialog
        {
            XamlRoot = Root.XamlRoot,
            RequestedTheme = Root.ActualTheme,
            Title = title,
            Content = new ScrollViewer { MaxHeight = 360, Content = text },
            PrimaryButtonText = UiText.Get("assistant.settings.turnOn"),
            PrimaryButtonStyle = (Style)Application.Current.Resources["PrimaryButtonStyle"],
            CloseButtonText = UiText.Get("dialog.cancel"),
            DefaultButton = ContentDialogButton.Close,
            Background = Tokens.Brush(Root, "SquillBgRaisedBrush"),
        };
        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }

    private async void OnAssistantChanged(object sender, RoutedEventArgs e) => await SaveAssistantAsync();

    private async void OnAssistantFieldLostFocus(object sender, RoutedEventArgs e) => await SaveAssistantAsync();

    private async void OnAssistantMaxTablesChanged(NumberBox sender, NumberBoxValueChangedEventArgs e)
    {
        if (_loading || double.IsNaN(e.NewValue))
            return;
        var tables = (int)e.NewValue;
        await _assistant.UpdateAsync(s => s with { MaxSchemaTables = tables });
    }

    private async void OnAssistantCliTimeoutChanged(NumberBox sender, NumberBoxValueChangedEventArgs e)
    {
        if (_loading || double.IsNaN(e.NewValue))
            return;
        var seconds = (int)e.NewValue;
        await _assistant.UpdateAsync(s => s with { CliTimeoutSeconds = seconds });
    }

    private async void OnAssistantDetect(object sender, RoutedEventArgs e)
    {
        await _assistant.DetectCommandAsync();
        ShowAssistant();
    }

    private async void OnAssistantKeySave(object sender, RoutedEventArgs e)
    {
        await _assistant.SetKeyAsync(AssistantKey.Password);
        AssistantKey.Password = "";
        ShowAssistant();
    }

    private async void OnAssistantKeyClear(object sender, RoutedEventArgs e)
    {
        await _assistant.SetKeyAsync("");
        ShowAssistant();
    }

    // The test goes through the same preview as a real request: nothing is sent unless the user presses Send.
    private async void OnAssistantTest(object sender, RoutedEventArgs e)
    {
        await SaveAssistantAsync();
        var preview = _assistant.PrepareTest();
        if (await AssistantPreviewDialog.ShowAsync(Root, preview))
        {
            AssistantTestResult.Text = "...";
            await _assistant.SendTestAsync(preview);
        }

        ShowAssistant();
    }

    private void OnBack(object sender, RoutedEventArgs e) => Close();

    private void OnNavChecked(object sender, RoutedEventArgs e)
    {
        var nav = (RadioButton)sender;
        PageAppearance.Visibility = Show(nav == NavAppearance);
        PageEditor.Visibility = Show(nav == NavEditor);
        PageGrid.Visibility = Show(nav == NavGrid);
        PageKeymap.Visibility = Show(nav == NavKeymap);
        PageAssistant.Visibility = Show(nav == NavAssistant);
        PageAdvanced.Visibility = Show(nav == NavAdvanced);
    }

    private Task<KeyGesture?> CaptureAsync(CancellationToken ct)
    {
        _capture?.TrySetResult(null);
        var source = _capture = new TaskCompletionSource<KeyGesture?>();
        ct.Register(() => source.TrySetResult(null));
        return source.Task;
    }

    // While a row records, every key goes to the capture: Esc cancels, a modifier alone keeps waiting, any other key is the new gesture.
    private void OnCapturePreviewKeyDown(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
    {
        if (_capture is not { } capture)
            return;
        e.Handled = true;
        if (e.Key == VirtualKey.Escape)
            capture.TrySetResult(null);
        else if (KeymapInput.From(e.Key) is { } gesture)
            capture.TrySetResult(gesture);
    }

    private void OnKeymapFilterChanged(object sender, TextChangedEventArgs e)
    {
        _keymap.Filter = KeymapFilter.Text;
        BuildKeymapRows();
    }

    private async void OnKeymapResetAll(object sender, RoutedEventArgs e)
    {
        await _keymap.ResetAllCommand.ExecuteAsync(null);
        KeymapReservedNote.Visibility = Visibility.Collapsed;
        BuildKeymapRows();
    }

    // Built in code, never through a bound item list: the template path is not AOT-safe in this head.
    private void BuildKeymapRows()
    {
        KeymapRows.Children.Clear();
        foreach (var row in _keymap.Rows)
        {
            var line = new Grid { MinHeight = 48, ColumnSpacing = 12 };
            line.ColumnDefinitions.Add(new Microsoft.UI.Xaml.Controls.ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            line.ColumnDefinitions.Add(new Microsoft.UI.Xaml.Controls.ColumnDefinition { Width = new GridLength(190) });
            line.ColumnDefinitions.Add(new Microsoft.UI.Xaml.Controls.ColumnDefinition { Width = new GridLength(110) });
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var title = new TextBlock { Text = row.Title };
            title.Foreground = Tokens.Brush(Root, "SquillFgBrush");
            text.Children.Add(title);
            if (row.HasConflict)
            {
                var warning = new TextBlock { Text = UiText.Format("keymap.conflict", string.Join(", ", row.ConflictsWith)), FontSize = 12 };
                warning.Foreground = Tokens.Brush(Root, "SquillWarningBrush");
                text.Children.Add(warning);
            }
            var record = new Button
            {
                Content = row.Shortcut,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Center,
                FontWeight = row.IsCustom ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal,
            };
            AutomationProperties.SetName(record, $"{row.Title}: {row.Shortcut}");
            record.Click += async (_, _) =>
            {
                record.Content = UiText.Get("keymap.recording");
                await _keymap.RecordCommand.ExecuteAsync(row);
                _capture = null;
                KeymapReservedNote.Visibility = Show(_keymap.ReservedRejected);
                BuildKeymapRows();
            };
            var reset = new Button { Content = UiText.Get("keymap.reset"), VerticalAlignment = VerticalAlignment.Center, Visibility = Show(row.IsCustom) };
            reset.Click += async (_, _) =>
            {
                await _keymap.ResetCommand.ExecuteAsync(row);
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

    private void OnThemeChecked(object sender, RoutedEventArgs e)
    {
        if (!_loading)
            _settings.Theme = SettingsFormat.Themes[(RadioButton)sender == ThemeLight ? 1 : (RadioButton)sender == ThemeDark ? 2 : 0];
    }

    private List<ThemeEntry> _usableThemes = [];

    // Index 0 is "Default" (no custom theme); invalid files are left out, they cannot be applied.
    private void BuildCustomThemes()
    {
        _usableThemes = _settings.ThemeOptions.Where(o => o.Result.Theme is not null).ToList();
        CustomThemeBox.Items.Clear();
        CustomThemeBox.Items.Add(UiText.Get("settings.theme.default"));
        foreach (var entry in _usableThemes)
            CustomThemeBox.Items.Add(entry.Name);
        var selected = _usableThemes.ToList().FindIndex(o => o.Name == _settings.CustomTheme);
        CustomThemeBox.SelectedIndex = selected + 1;
        OpenThemesButton.Visibility = Show(_settings.ThemesDirectory is not null);
        var warnings = _usableThemes.FirstOrDefault(o => o.Name == _settings.CustomTheme)?.Result.Warnings ?? [];
        var note = _settings.ThemeImportError ?? string.Join(" ", warnings);
        ThemeNote.Text = note;
        ThemeNote.Visibility = Show(note.Length > 0);
        BuildThemeChips();
    }

    // The chips read the application resources, which already hold the applied colours.
    private void BuildThemeChips()
    {
        ThemeChips.Children.Clear();
        foreach (var key in new[] { "SquillBgSurfaceBrush", "SquillFgBrush", "SquillAccentBrush", "SquillSuccessBrush", "SquillWarningBrush", "SquillDangerBrush" })
        {
            ThemeChips.Children.Add(new Border
            {
                Width = 28,
                Height = 14,
                CornerRadius = new CornerRadius(4),
                BorderThickness = new Thickness(1),
                BorderBrush = Tokens.Brush(Root, "SquillBorderBrush"),
                Background = Tokens.Brush(Root, key),
            });
        }
    }

    private void OnThemeApplied(object? sender, EventArgs e)
    {
        _loading = true;
        BuildCustomThemes();
        _loading = false;
    }

    private void OnCustomThemeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_loading && CustomThemeBox.SelectedIndex >= 0)
            _settings.CustomTheme = CustomThemeBox.SelectedIndex == 0 ? null : _usableThemes[CustomThemeBox.SelectedIndex - 1].Name;
    }

    private async void OnImportTheme(object sender, RoutedEventArgs e)
    {
        var picker = new Windows.Storage.Pickers.FileOpenPicker();
        picker.FileTypeFilter.Add(".json");
        // An unpackaged app must tell the picker which window owns it.
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
        var file = await picker.PickSingleFileAsync();
        if (file is null)
            return;
        await _settings.ImportThemeAsync(file.Path, CancellationToken.None);
        _loading = true;
        BuildCustomThemes();
        _loading = false;
    }

    private async void OnOpenThemesFolder(object sender, RoutedEventArgs e)
    {
        if (_settings.ThemesDirectory is not { } folder)
            return;
        Directory.CreateDirectory(folder);
        await Launcher.LaunchFolderPathAsync(folder);
    }

    private void OnFontSizeChanged(NumberBox sender, NumberBoxValueChangedEventArgs e)
    {
        if (!_loading && !double.IsNaN(e.NewValue))
            _settings.EditorFontSize = e.NewValue;
    }

    private void OnMaxRowsChanged(NumberBox sender, NumberBoxValueChangedEventArgs e)
    {
        if (!_loading && !double.IsNaN(e.NewValue))
            _settings.MaxGridRows = (int)e.NewValue;
    }

    private void OnKeywordCaseChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_loading && KeywordCaseBox.SelectedItem is KeywordCase chosen)
            _settings.FormatterKeywordCase = chosen;
    }

    private static readonly string[] PolicyKeys = ["script.policy.stop", "script.policy.continue", "script.policy.ask"];

    private void OnScriptPolicyChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_loading && ScriptPolicyBox.SelectedIndex >= 0)
            _settings.ScriptErrorPolicy = (Squill.Platform.Settings.ScriptRunPolicy)ScriptPolicyBox.SelectedIndex;
    }

    private void OnLanguageChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || LanguageBox.SelectedIndex < 0)
            return;
        _settings.Language = _settings.LanguageOptions[LanguageBox.SelectedIndex].Value;
        RestartNote.Visibility = Show(_settings.RestartRequired);
    }

    private int IndexOf(AppLanguage language)
    {
        for (var i = 0; i < _settings.LanguageOptions.Count; i++)
            if (_settings.LanguageOptions[i].Value == language)
                return i;
        return 0;
    }

    private async void OnOpenDataFolder(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(_dataDirectory);
        await Launcher.LaunchFolderPathAsync(_dataDirectory);
    }

    private static Visibility Show(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;
}
