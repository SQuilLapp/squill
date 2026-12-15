using Squill.Core;
using Squill.Platform.Assistant;
using Squill.Platform.Secrets;
using Squill.Platform.Settings;
using Squill.Presentation.Assistant;
using Squill.Presentation.Localization;
using Xunit;

namespace Squill.Presentation.Tests.Assistant;

public sealed class AssistantSettingsViewModelTests
{
    private sealed class Store : ISettingsStore
    {
        public AppSettings Current { get; set; } = AppSettings.Default with { EditorFontSize = 17 };
        public ValueTask<AppSettings> LoadAsync(CancellationToken ct) => ValueTask.FromResult(Current);
        public ValueTask SaveAsync(AppSettings settings, CancellationToken ct)
        {
            Current = settings;
            return ValueTask.CompletedTask;
        }
    }

    private sealed class Provider(Exception? fail = null) : IAssistantProvider
    {
        public int Calls { get; private set; }
        public Task<AssistantReply> CompleteAsync(AssistantRequest request, CancellationToken ct)
        {
            Calls++;
            return fail is null ? Task.FromResult(new AssistantReply("ok", null, null)) : Task.FromException<AssistantReply>(fail);
        }
    }

    [Fact]
    public async Task Update_StoresOnlyTheAssistantBlock_AndStartsDisabled()
    {
        var store = new Store();
        var vm = new AssistantSettingsViewModel(store, new InMemorySecretStore(), _ => new Provider());
        await vm.LoadAsync(TestContext.Current.CancellationToken);
        Assert.False(vm.Settings.Enabled);
        await vm.UpdateAsync(s => s with { Enabled = true, Model = "m", MaxSchemaTables = 9999 }, TestContext.Current.CancellationToken);
        Assert.True(store.Current.Assistant!.Enabled);
        Assert.Equal(500, store.Current.Assistant.MaxSchemaTables);
        Assert.Equal(17, store.Current.EditorFontSize);
    }

    [Fact]
    public async Task Key_GoesToTheSecretStoreOnly()
    {
        var store = new Store();
        var secrets = new InMemorySecretStore();
        var vm = new AssistantSettingsViewModel(store, secrets, _ => new Provider());
        await vm.LoadAsync(TestContext.Current.CancellationToken);
        await vm.SetKeyAsync("sk-secret", TestContext.Current.CancellationToken);
        Assert.True(vm.HasKey);
        Assert.Equal("sk-secret", await secrets.GetAsync(SecretKeys.AssistantKey(nameof(AssistantProviderKind.OpenAiCompatible)), TestContext.Current.CancellationToken));
        Assert.DoesNotContain("sk-secret", store.Current.Assistant?.ToString() ?? "");
        await vm.SetKeyAsync("", TestContext.Current.CancellationToken);
        Assert.False(vm.HasKey);
    }

    [Fact]
    public async Task Test_SendsNothingUntilConfirmed_AndHoldsNoSchema()
    {
        var provider = new Provider();
        var vm = new AssistantSettingsViewModel(new Store(), new InMemorySecretStore(), _ => provider);
        await vm.LoadAsync(TestContext.Current.CancellationToken);
        var preview = vm.PrepareTest();
        Assert.Equal(0, provider.Calls);
        Assert.DoesNotContain("CREATE TABLE", preview.Text);
        await vm.SendTestAsync(preview, TestContext.Current.CancellationToken);
        Assert.Equal(1, provider.Calls);
        Assert.Contains("ok", vm.TestResult);
    }

    [Fact]
    public async Task Test_ShowsTheProviderError()
    {
        var vm = new AssistantSettingsViewModel(new Store(), new InMemorySecretStore(), _ => new Provider(new AssistantException(AssistantErrorKind.Network, "unreachable")));
        await vm.LoadAsync(TestContext.Current.CancellationToken);
        await vm.SendTestAsync(vm.PrepareTest(), TestContext.Current.CancellationToken);
        Assert.Contains("unreachable", vm.TestResult);
    }
    private static async Task<(AssistantSettingsViewModel Vm, Store Store)> Loaded(AssistantSettings settings, string? key = null)
    {
        var store = new Store { Current = AppSettings.Default with { Assistant = settings } };
        var secrets = new InMemorySecretStore();
        if (key is not null)
            await secrets.SetAsync(SecretKeys.AssistantKey(settings.Provider.ToString()), key, TestContext.Current.CancellationToken);
        var vm = new AssistantSettingsViewModel(store, secrets, _ => new Provider());
        await vm.LoadAsync(TestContext.Current.CancellationToken);
        return (vm, store);
    }

    private static ValueTask<bool> Answer(bool accept, List<(string Title, string Body)> seen, string title, string body)
    {
        seen.Add((title, body));
        return ValueTask.FromResult(accept);
    }

    [Fact]
    public async Task TurnOn_IsRefusedWithoutAModel_AndWithoutAKeyForARemoteUrl_ButNotForALocalServer()
    {
        List<(string Title, string Body)> seen = [];
        var (noModel, _) = await Loaded(new AssistantSettings(), "k");
        Assert.False(await noModel.TurnOnAsync((t, b) => Answer(true, seen, t, b), TestContext.Current.CancellationToken));
        Assert.Equal(UiText.Get("assistant.settings.needModel"), noModel.ErrorText);
        var (noKey, _) = await Loaded(new AssistantSettings(Model: "m"));
        Assert.False(await noKey.TurnOnAsync((t, b) => Answer(true, seen, t, b), TestContext.Current.CancellationToken));
        Assert.Equal(UiText.Get("assistant.settings.needKey"), noKey.ErrorText);
        Assert.Empty(seen);
        var (local, store) = await Loaded(new AssistantSettings(BaseUrl: "http://localhost:11434/v1", Model: "m"));
        Assert.True(await local.TurnOnAsync((t, b) => Answer(true, seen, t, b), TestContext.Current.CancellationToken));
        Assert.True(store.Current.Assistant!.Enabled);
        Assert.True(local.IsEnabled);
    }

    [Fact]
    public async Task TurnOn_CancelledConsentStoresNothing_AcceptedStoresEnabled()
    {
        List<(string Title, string Body)> seen = [];
        var (vm, store) = await Loaded(new AssistantSettings(Model: "m"), "k");
        Assert.False(await vm.TurnOnAsync((t, b) => Answer(false, seen, t, b), TestContext.Current.CancellationToken));
        Assert.False(store.Current.Assistant!.Enabled);
        Assert.Equal(UiText.Get("assistant.consent.title"), seen[0].Title);
        Assert.True(await vm.TurnOnAsync((t, b) => Answer(true, seen, t, b), TestContext.Current.CancellationToken));
        Assert.True(store.Current.Assistant.Enabled);
        Assert.Equal(UiText.Get("assistant.settings.statusOn"), vm.StatusText);
    }

    [Fact]
    public async Task TurnOff_KeepsProviderUrlModelAndKey_AndAsksNothing()
    {
        var (vm, store) = await Loaded(new AssistantSettings(true, AssistantProviderKind.Anthropic, "https://x.test/v1", "claude"), "k");
        await vm.TurnOffAsync(TestContext.Current.CancellationToken);
        Assert.Equal(new AssistantSettings(false, AssistantProviderKind.Anthropic, "https://x.test/v1", "claude"), store.Current.Assistant);
        Assert.True(vm.HasKey);
    }

    [Fact]
    public void Consent_NamesTheHost_AndMentionsRetentionForARemoteHostOnly()
    {
        var remote = AssistantConsent.Build(new AssistantSettings(Provider: AssistantProviderKind.Anthropic));
        Assert.Contains("api.anthropic.com", remote.Body);
        Assert.Contains(UiText.Get("assistant.consent.retention"), remote.Body);
        Assert.Contains(UiText.Get("assistant.consent.preview"), remote.Body);
        var local = AssistantConsent.Build(new AssistantSettings(BaseUrl: "http://localhost:1234/v1"));
        Assert.Contains(UiText.Format("assistant.consent.sentToLocal", "localhost"), local.Body);
        Assert.DoesNotContain(UiText.Get("assistant.consent.retention"), local.Body);
    }

    [Fact]
    public async Task Presets_RoundTrip_AndAHandEditedUrlIsCustom()
    {
        var (vm, store) = await Loaded(new AssistantSettings());
        Assert.Equal("OpenAI", vm.SelectedPreset.Name);
        foreach (var preset in AssistantSettingsViewModel.Presets.Where(p => !p.IsCustom))
        {
            await vm.ApplyPresetAsync(preset, TestContext.Current.CancellationToken);
            Assert.Equal(preset.Name, vm.SelectedPreset.Name);
            Assert.Equal(preset.BaseUrl, store.Current.Assistant!.BaseUrl);
        }

        await vm.UpdateAsync(s => s with { BaseUrl = "https://my.proxy/v1" }, TestContext.Current.CancellationToken);
        Assert.True(vm.SelectedPreset.IsCustom);
        await vm.ApplyPresetAsync(vm.SelectedPreset, TestContext.Current.CancellationToken);
        Assert.Equal("https://my.proxy/v1", store.Current.Assistant!.BaseUrl);
    }

    [Fact]
    public async Task ApplyingAPreset_ClearsTheLastRefusal()
    {
        var vm = new AssistantSettingsViewModel(new Store(), new InMemorySecretStore(), _ => new Provider());
        await vm.LoadAsync(TestContext.Current.CancellationToken);
        Assert.False(await vm.TurnOnAsync((_, _) => ValueTask.FromResult(true), TestContext.Current.CancellationToken));
        Assert.NotEqual("", vm.ErrorText);
        await vm.ApplyPresetAsync(AssistantSettingsViewModel.Presets.Single(p => p.Name == "Ollama"), TestContext.Current.CancellationToken);
        Assert.Equal("", vm.ErrorText);
    }
}
