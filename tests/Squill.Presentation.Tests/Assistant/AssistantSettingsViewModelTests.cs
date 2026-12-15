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
    private static async Task<(AssistantSettingsViewModel Vm, Store Store)> Loaded(AssistantSettings settings, string? key = null, Func<string, string?>? find = null, IAssistantProvider? provider = null)
    {
        var store = new Store { Current = AppSettings.Default with { Assistant = settings } };
        var secrets = new InMemorySecretStore();
        if (key is not null)
            await secrets.SetAsync(SecretKeys.AssistantKey(settings.Provider.ToString()), key, TestContext.Current.CancellationToken);
        var vm = new AssistantSettingsViewModel(store, secrets, _ => provider ?? new Provider(), find);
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
        foreach (var preset in AssistantSettingsViewModel.Presets.Where(p => !p.IsCustom && p.Cli is null))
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

    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    private static string TempFile()
    {
        var path = Path.Combine(Path.GetTempPath(), $"fake-cli-{Guid.NewGuid():N}.exe");
        File.WriteAllText(path, "");
        return path;
    }

    private static AssistantSettings Cli(string name, string command = "", bool enabled = false) =>
        new(enabled, AssistantProviderKind.Cli, "", "m", CliCommand: command, CliArguments: AssistantCliPresets.All.Single(p => p.Name == name).Arguments);

    [Fact]
    public async Task CommandStatus_NamesTheMissingFile_NotThePresetProgram()
    {
        var (vm, _) = await Loaded(Cli("Codex", Path.Combine(Path.GetTempPath(), "nowhere", "fake-ok.cmd")), find: _ => null);
        Assert.Equal(UiText.Format("assistant.cli.notFound", "fake-ok.cmd"), vm.CommandStatusText);
    }

    [Fact]
    public void Presets_ListHttpThenCliThenCustom()
    {
        var names = AssistantSettingsViewModel.Presets.Select(p => p.Name).ToList();
        Assert.Equal(["Claude Code (CLI)", "Codex (CLI)", "Gemini CLI", UiText.Get("assistant.settings.preset.customCommand"), UiText.Get("assistant.settings.preset.custom")], names.Skip(names.Count - 5));
        Assert.True(AssistantSettingsViewModel.Presets[^1].IsCustom);
        Assert.Equal(AssistantProviderKind.Cli, AssistantSettingsViewModel.Presets[^2].Provider);
    }

    [Fact]
    public async Task ApplyingACliPreset_StoresArgumentsAndTheFoundPath_OrAnEmptyCommand()
    {
        var (vm, store) = await Loaded(new AssistantSettings(), find: n => $"C:\\tools\\{n}.exe");
        var claude = AssistantSettingsViewModel.Presets.Single(p => p.Cli?.Program == "claude");
        await vm.ApplyPresetAsync(claude, Ct);
        Assert.Equal(AssistantProviderKind.Cli, store.Current.Assistant!.Provider);
        Assert.Equal(claude.Cli!.Arguments, store.Current.Assistant.CliArguments);
        Assert.Equal("C:\\tools\\claude.exe", store.Current.Assistant.CliCommand);
        Assert.Equal(claude, vm.SelectedPreset);
        Assert.True(vm.IsCli);

        var (none, noneStore) = await Loaded(new AssistantSettings(), find: _ => null);
        await none.ApplyPresetAsync(claude, Ct);
        Assert.Equal("", noneStore.Current.Assistant!.CliCommand);
        Assert.Equal(UiText.Format("assistant.cli.notFound", "claude"), none.CommandStatusText);
    }

    [Fact]
    public async Task DetectCommand_StoresThePathWhenFound_AndNothingOtherwise()
    {
        var file = TempFile();
        try
        {
            var (vm, store) = await Loaded(Cli("Codex"), find: n => n == "codex" ? file : null);
            await vm.DetectCommandAsync(Ct);
            Assert.Equal(file, store.Current.Assistant!.CliCommand);
            Assert.Equal(UiText.Format("assistant.cli.found", file), vm.CommandStatusText);
            var (gone, goneStore) = await Loaded(Cli("Codex", "keep"), find: _ => null);
            await gone.DetectCommandAsync(Ct);
            Assert.Equal("keep", goneStore.Current.Assistant!.CliCommand);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public async Task CustomCommand_KeepsTheCommand_AndAHandEditedArgumentIsCustom()
    {
        var (vm, store) = await Loaded(Cli("Claude Code", "C:\\x\\mycli.exe"));
        await vm.UpdateAsync(s => s with { CliArguments = s.CliArguments + " --extra" }, Ct);
        Assert.Equal(AssistantSettingsViewModel.Presets[^2], vm.SelectedPreset);
        await vm.ApplyPresetAsync(vm.SelectedPreset, Ct);
        Assert.EndsWith("--extra", store.Current.Assistant!.CliArguments);
        var (fresh, freshStore) = await Loaded(Cli("Claude Code", "C:\\x\\mycli.exe"), find: _ => "other");
        await fresh.ApplyPresetAsync(AssistantSettingsViewModel.Presets[^2], Ct);
        Assert.Equal("C:\\x\\mycli.exe", freshStore.Current.Assistant!.CliCommand);
        Assert.Equal("", freshStore.Current.Assistant.CliArguments);
    }

    [Fact]
    public async Task ThirdPartyAndToolsTexts_FollowThePreset()
    {
        var (http, _) = await Loaded(new AssistantSettings());
        Assert.Equal("", http.ThirdPartyText);
        Assert.Equal("", http.ToolsWarningText);
        Assert.Equal("", http.CommandStatusText);
        foreach (var (name, warned) in new[] { ("Claude Code", false), ("Codex", true), ("Gemini CLI", true), ("Custom command", true) })
        {
            var (vm, _) = await Loaded(Cli(name));
            Assert.Equal(UiText.Get("assistant.cli.thirdParty"), vm.ThirdPartyText);
            Assert.Equal(warned ? UiText.Get("assistant.cli.toolsWarning") : "", vm.ToolsWarningText);
        }
    }

    [Fact]
    public async Task ChangingTheCommandWhileOn_TurnsTheAssistantOff_ButChangingTheModelDoesNot()
    {
        var (vm, store) = await Loaded(Cli("Claude Code", "a", enabled: true));
        await vm.UpdateAsync(s => s with { Model = "other" }, Ct);
        Assert.True(store.Current.Assistant!.Enabled);
        Assert.Equal("", vm.ErrorText);
        await vm.UpdateAsync(s => s with { CliCommand = "b" }, Ct);
        Assert.False(store.Current.Assistant.Enabled);
        Assert.Equal(UiText.Get("assistant.cli.turnedOff"), vm.ErrorText);
        foreach (Func<AssistantSettings, AssistantSettings> change in new Func<AssistantSettings, AssistantSettings>[] { s => s with { CliArguments = "x" }, s => s with { Provider = AssistantProviderKind.Anthropic } })
        {
            var (again, againStore) = await Loaded(Cli("Claude Code", "a", enabled: true));
            await again.UpdateAsync(change, Ct);
            Assert.False(againStore.Current.Assistant!.Enabled);
            Assert.Equal(UiText.Get("assistant.cli.turnedOff"), again.ErrorText);
        }
    }

    [Fact]
    public async Task TurnOnForACli_ChecksModelCommandAndFile_NeverTheKey()
    {
        List<(string Title, string Body)> seen = [];
        var (noModel, _) = await Loaded(Cli("Claude Code", "x") with { Model = "" });
        Assert.False(await noModel.TurnOnAsync((t, b) => Answer(true, seen, t, b), Ct));
        Assert.Equal(UiText.Get("assistant.settings.needModel"), noModel.ErrorText);
        var (noCommand, _) = await Loaded(Cli("Claude Code"));
        Assert.False(await noCommand.TurnOnAsync((t, b) => Answer(true, seen, t, b), Ct));
        Assert.Equal(UiText.Get("assistant.cli.needCommand"), noCommand.ErrorText);
        var missing = Path.Combine(Path.GetTempPath(), $"missing-{Guid.NewGuid():N}.exe");
        var (noFile, _) = await Loaded(Cli("Claude Code", missing));
        Assert.False(await noFile.TurnOnAsync((t, b) => Answer(true, seen, t, b), Ct));
        Assert.Equal(UiText.Format("assistant.cli.notFound", Path.GetFileName(missing)), noFile.ErrorText);
        Assert.Empty(seen);
    }

    [Fact]
    public async Task TurnOnForACli_ShowsTheCliConsent_AndStoresOnlyWhenAccepted()
    {
        var file = TempFile();
        try
        {
            List<(string Title, string Body)> seen = [];
            var (vm, store) = await Loaded(Cli("Codex", file));
            Assert.False(await vm.TurnOnAsync((t, b) => Answer(false, seen, t, b), Ct));
            Assert.False(store.Current.Assistant!.Enabled);
            Assert.True(await vm.TurnOnAsync((t, b) => Answer(true, seen, t, b), Ct));
            Assert.True(store.Current.Assistant.Enabled);
            var body = seen[0].Body;
            Assert.Contains(UiText.Format("assistant.consent.sentToCli", Path.GetFileName(file)), body);
            Assert.Contains(UiText.Get("assistant.consent.cliThirdParty"), body);
            Assert.Contains(UiText.Get("assistant.consent.cliTools"), body);
            Assert.DoesNotContain(UiText.Get("assistant.consent.sentTo").Replace("{0}", ""), body);
            Assert.DoesNotContain(UiText.Get("assistant.cli.needCommand"), body);
            var claude = AssistantConsent.Build(Cli("Claude Code", file));
            Assert.DoesNotContain(UiText.Get("assistant.consent.cliTools"), claude.Body);
            Assert.Contains(UiText.Get("assistant.consent.cliThirdParty"), claude.Body);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public async Task Test_ShowsTheLocalizedCliFailure()
    {
        var failing = new Provider(new AssistantException(AssistantErrorKind.CommandFailed, "boom"));
        var (vm, _) = await Loaded(Cli("Claude Code", Path.Combine(Path.GetTempPath(), "x", "claude.exe")), provider: failing);
        await vm.SendTestAsync(vm.PrepareTest(), Ct);
        Assert.Contains(UiText.Format("assistant.cli.error.failed", "claude.exe", "boom"), vm.TestResult);
        Assert.Equal(UiText.Format("assistant.cli.error.timeout", "claude.exe", 120), AssistantErrorText.For(new AssistantException(AssistantErrorKind.Timeout, "t"), vm.Settings));
        Assert.Equal(UiText.Format("assistant.cli.error.notFound", "claude.exe"), AssistantErrorText.For(new AssistantException(AssistantErrorKind.CommandNotFound, "n"), vm.Settings));
        Assert.Equal("net", AssistantErrorText.For(new AssistantException(AssistantErrorKind.Network, "net"), vm.Settings));
    }
}
