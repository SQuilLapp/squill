using Squill.Core;
using Squill.Platform.Assistant;
using Squill.Platform.Secrets;
using Squill.Platform.Settings;
using Squill.Presentation.Assistant;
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
}
