using CommunityToolkit.Mvvm.ComponentModel;
using Squill.Core;
using Squill.Platform.Assistant;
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

    /// <summary>Creates the page's view-model.</summary>
    /// <param name="store">Holds <see cref="AppSettings.Assistant"/>.</param>
    /// <param name="secrets">Holds the API key.</param>
    /// <param name="providers">Creates the provider for the settings being tested.</param>
    public AssistantSettingsViewModel(ISettingsStore store, ISecretStore secrets, Func<AssistantSettings, IAssistantProvider> providers)
    {
        _store = store;
        _secrets = secrets;
        _providers = providers;
    }

    /// <summary>Gets the settings being edited; <see cref="UpdateAsync"/> stores them.</summary>
    [ObservableProperty]
    public partial AssistantSettings Settings { get; private set; } = AssistantSettings.Default;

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
        Settings = change(Settings).Clamp();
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
            TestResult = UiText.Format("assistant.settings.testFailed", ex.Message);
        }
    }
}
