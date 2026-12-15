using CommunityToolkit.Mvvm.ComponentModel;
using Squill.Core;
using Squill.Platform.Assistant;
using Squill.Platform.NativeTools;
using Squill.Platform.Secrets;
using Squill.Platform.Settings;
using Squill.Presentation.Localization;

namespace Squill.Presentation.Assistant;

/// <summary>The "AI assistant" settings page: the opt-in switch, the provider, the API key kept in the secret store and a connection test that shows its payload first.</summary>
public sealed partial class AssistantSettingsViewModel : ViewModelBase
{
    private readonly ISettingsStore _store;
    private readonly ISecretStore _secrets;
    private readonly Func<AssistantSettings, IAssistantProvider> _providers;
    private readonly Func<string, string?> _findCommand;

    /// <summary>Creates the page's view-model.</summary>
    /// <param name="store">Holds <see cref="AppSettings.Assistant"/>.</param>
    /// <param name="secrets">Holds the API key.</param>
    /// <param name="providers">Creates the provider for the settings being tested.</param>
    /// <param name="findCommand">Looks an AI CLI program up on <c>PATH</c>; defaults to <see cref="NativeBackupTools.Find(string)"/>.</param>
    public AssistantSettingsViewModel(ISettingsStore store, ISecretStore secrets, Func<AssistantSettings, IAssistantProvider> providers, Func<string, string?>? findCommand = null)
    {
        _findCommand = findCommand ?? NativeBackupTools.Find;
        _store = store;
        _secrets = secrets;
        _providers = providers;
    }

    /// <summary>Gets the settings being edited; <see cref="UpdateAsync"/> stores them.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEnabled))]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    [NotifyPropertyChangedFor(nameof(SelectedPreset))]
    [NotifyPropertyChangedFor(nameof(IsCli))]
    [NotifyPropertyChangedFor(nameof(CommandStatusText))]
    [NotifyPropertyChangedFor(nameof(ThirdPartyText))]
    [NotifyPropertyChangedFor(nameof(ToolsWarningText))]
    public partial AssistantSettings Settings { get; private set; } = AssistantSettings.Default;

    /// <summary>Gets whether the assistant is turned on.</summary>
    public bool IsEnabled => Settings.Enabled;

    /// <summary>Gets the "on" or "off" sentence.</summary>
    public string StatusText => UiText.Get(IsEnabled ? "assistant.settings.statusOn" : "assistant.settings.statusOff");

    /// <summary>Gets why the last <see cref="TurnOnAsync"/> refused, empty otherwise.</summary>
    [ObservableProperty]
    public partial string ErrorText { get; private set; } = "";

    /// <summary>Gets whether the provider is an AI CLI, so the heads show the command rows instead of the address and key.</summary>
    public bool IsCli => Settings.IsCli;

    /// <summary>Gets the third-party notice for a CLI, empty for an HTTP provider.</summary>
    public string ThirdPartyText => IsCli ? UiText.Get("assistant.cli.thirdParty") : "";

    /// <summary>Gets the warning that the selected CLI keeps its own tools, empty when the preset turns them off or the provider is HTTP.</summary>
    public string ToolsWarningText => IsCli && !AssistantPreset.CliPresetFor(Settings).DisablesTools ? UiText.Get("assistant.cli.toolsWarning") : "";

    /// <summary>Gets whether the command is a file that exists ("Found: path") or not, empty for an HTTP provider. Nothing is started.</summary>
    public string CommandStatusText => !IsCli ? ""
        : File.Exists(Settings.CliCommand) ? UiText.Format("assistant.cli.found", Settings.CliCommand)
        : UiText.Format("assistant.cli.notFound", ProgramName(Settings));

    private static string ProgramName(AssistantSettings s)
    {
        if (s.CliCommand.Length > 0)
            return Path.GetFileName(s.CliCommand);
        var program = AssistantPreset.CliPresetFor(s).Program;
        return program.Length > 0 ? program : UiText.Get("assistant.settings.preset.customCommand");
    }

    /// <summary>Looks the selected CLI preset's program up on <c>PATH</c> and stores the path when found; nothing is started.</summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the settings are stored.</returns>
    public Task DetectCommandAsync(CancellationToken ct = default)
    {
        var found = Settings.IsCli ? FindProgram(AssistantPreset.CliPresetFor(Settings)) : null;
        return found is null ? Task.CompletedTask : UpdateAsync(s => s with { CliCommand = found }, ct);
    }

    private string? FindProgram(AssistantCliPreset preset) => preset.Program.Length == 0 ? null : _findCommand(preset.Program);

    /// <summary>Gets the provider presets: HTTP providers, AI CLIs, then "Custom".</summary>
    public static IReadOnlyList<AssistantPreset> Presets => AssistantPreset.All;

    /// <summary>Gets the preset whose provider and address equal the settings, otherwise the "Custom" entry.</summary>
    public AssistantPreset SelectedPreset
    {
        get
        {
            var all = AssistantPreset.All;
            if (Settings.IsCli)
            {
                var cli = AssistantPreset.CliPresetFor(Settings);
                return all.First(p => p.Cli == cli);
            }

            return all.FirstOrDefault(p => !p.IsCustom && p.Provider == Settings.Provider
                    && string.Equals(new AssistantSettings(Provider: p.Provider, BaseUrl: p.BaseUrl).EffectiveBaseUrl.TrimEnd('/'), Settings.EffectiveBaseUrl.TrimEnd('/'), StringComparison.OrdinalIgnoreCase))
                ?? all[^1];
        }
    }

    /// <summary>Stores a preset's provider and address and clears the last refusal; the "Custom" entry changes nothing.</summary>
    /// <param name="preset">An entry of <see cref="Presets"/>.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the settings are stored.</returns>
    public Task ApplyPresetAsync(AssistantPreset preset, CancellationToken ct = default)
    {
        if (preset.IsCustom)
            return Task.CompletedTask;
        ErrorText = "";
        if (preset.Cli is not { } cli)
            return UpdateAsync(s => s with { Provider = preset.Provider, BaseUrl = preset.BaseUrl }, ct);
        if (SelectedPreset == preset)
            return Task.CompletedTask;
        var command = FindProgram(cli);
        return UpdateAsync(s => s with { Provider = AssistantProviderKind.Cli, CliArguments = cli.Arguments, CliCommand = cli.Program.Length == 0 ? s.CliCommand : command ?? "" }, ct);
    }

    /// <summary>Checks the model and the key, asks the user to accept the consent text and, when accepted, turns the assistant on.</summary>
    /// <param name="confirm">Shows the consent (title, body) and returns whether the user accepted.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns><see langword="true"/> when the assistant is now on.</returns>
    public async Task<bool> TurnOnAsync(Func<string, string, ValueTask<bool>> confirm, CancellationToken ct = default)
    {
        await RefreshKeyAsync(ct);
        ErrorText = string.IsNullOrWhiteSpace(Settings.Model) ? UiText.Get("assistant.settings.needModel")
            : Settings.IsCli ? CliRefusal()
            : !Settings.IsLocal && !HasKey ? UiText.Get("assistant.settings.needKey")
            : "";
        if (ErrorText.Length > 0)
            return false;
        var (title, body) = AssistantConsent.Build(Settings);
        if (!await confirm(title, body))
            return false;
        await UpdateAsync(s => s with { Enabled = true }, ct);
        return true;
    }

    private string CliRefusal() => Settings.CliCommand.Length == 0 ? UiText.Get("assistant.cli.needCommand")
        : !File.Exists(Settings.CliCommand) ? UiText.Format("assistant.cli.notFound", Path.GetFileName(Settings.CliCommand))
        : "";

    /// <summary>Turns the assistant off without asking; provider, address, model and key stay.</summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the settings are stored.</returns>
    public Task TurnOffAsync(CancellationToken ct = default)
    {
        ErrorText = "";
        return UpdateAsync(s => s with { Enabled = false }, ct);
    }

    /// <summary>Gets whether an API key is stored for the selected provider.</summary>
    [ObservableProperty]
    public partial bool HasKey { get; private set; }

    /// <summary>Gets the outcome of the last test, empty before one ran.</summary>
    [ObservableProperty]
    public partial string TestResult { get; private set; } = "";

    /// <summary>Loads the stored settings and the key state.</summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when <see cref="Settings"/> is set.</returns>
    public async Task LoadAsync(CancellationToken ct = default)
    {
        Settings = (await _store.LoadAsync(ct)).Assistant ?? AssistantSettings.Default;
        await RefreshKeyAsync(ct);
    }

    /// <summary>Applies a change to the settings and stores them at once, so a switch never needs a Save button.</summary>
    /// <param name="change">Gives the new settings from the current ones.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the settings are stored and the key state is refreshed.</returns>
    public async Task UpdateAsync(Func<AssistantSettings, AssistantSettings> change, CancellationToken ct = default)
    {
        var before = Settings;
        var after = change(before).Clamp();
        // A new program or provider needs a new consent: the assistant is turned off until the user turns it on again.
        if (before.Enabled && after.Enabled && (after.Provider != before.Provider || after.CliCommand != before.CliCommand || after.CliArguments != before.CliArguments))
        {
            after = after with { Enabled = false };
            ErrorText = UiText.Get("assistant.cli.turnedOff");
        }

        Settings = after;
        // Other settings are owned by SettingsViewModel: only the assistant block is replaced.
        var stored = await _store.LoadAsync(ct);
        await _store.SaveAsync(stored with { Assistant = Settings }, ct);
        await RefreshKeyAsync(ct);
    }

    /// <summary>Stores the API key of the selected provider.</summary>
    /// <param name="key">The key; an empty text deletes the stored one.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the key is stored.</returns>
    public async Task SetKeyAsync(string key, CancellationToken ct = default)
    {
        var name = SecretKeys.AssistantKey(Settings.Provider.ToString());
        if (string.IsNullOrEmpty(key))
            await _secrets.DeleteAsync(name, ct);
        else
            await _secrets.SetAsync(name, key, ct);
        await RefreshKeyAsync(ct);
    }

    private async Task RefreshKeyAsync(CancellationToken ct) =>
        HasKey = !string.IsNullOrEmpty(await _secrets.GetAsync(SecretKeys.AssistantKey(Settings.Provider.ToString()), ct));

    /// <summary>Builds the one-word test request; nothing is sent until <see cref="SendTestAsync"/>.</summary>
    /// <returns>The exact request, with no schema and no data.</returns>
    public AssistantPayloadPreview PrepareTest()
    {
        TestResult = "";
        var input = new AssistantContextInput("Reply with the single word: ok", "", "", "", [], new SchemaSnapshot(null, []), ConnectionEnvironment.None, false);
        return AssistantContextBuilder.Build(input, Settings);
    }

    /// <summary>Sends a previewed test request the user confirmed.</summary>
    /// <param name="preview">The preview from <see cref="PrepareTest"/>.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when <see cref="TestResult"/> is set.</returns>
    public async Task SendTestAsync(AssistantPayloadPreview preview, CancellationToken ct = default)
    {
        try
        {
            var reply = await preview.ConfirmAndSend(_providers(preview.Settings), ct);
            TestResult = UiText.Format("assistant.settings.testOk", reply.Text.Trim());
        }
        catch (AssistantException ex)
        {
            TestResult = UiText.Format("assistant.settings.testFailed", AssistantErrorText.For(ex, preview.Settings));
        }
    }
}
