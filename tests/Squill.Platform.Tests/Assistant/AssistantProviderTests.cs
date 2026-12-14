using System.Net;
using System.Text;
using Squill.Core;
using Squill.Platform.Assistant;
using Squill.Platform.Secrets;
using Squill.Platform.Settings;
using Xunit;

namespace Squill.Platform.Tests.Assistant;

public sealed class AssistantProviderTests
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    private sealed class FakeHandler(Func<HttpRequestMessage, string?, HttpResponseMessage> reply) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Calls { get; } = [];

        public string? LastBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls.Add(request);
            LastBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
            return reply(request, LastBody);
        }
    }

    private static HttpResponseMessage Json(string body, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private static readonly AssistantRequest Req = new("be brief", [new("user", "hi")], 100);

    private async Task<InMemorySecretStore> StoreWithKeyAsync(AssistantProviderKind kind)
    {
        var store = new InMemorySecretStore();
        await store.SetAsync(SecretKeys.AssistantKey(kind.ToString()), "sk-test", _ct);
        return store;
    }

    [Fact]
    public async Task OpenAi_BuildsGoldenRequestAndParsesReply()
    {
        var handler = new FakeHandler((_, _) => Json("""{"choices":[{"message":{"content":"hello"}}],"usage":{"prompt_tokens":3,"completion_tokens":2}}"""));
        var settings = new AssistantSettings(true, AssistantProviderKind.OpenAiCompatible, "https://example.test/v1/", "m1");
        var provider = new OpenAiCompatibleProvider(new(handler), settings, await StoreWithKeyAsync(AssistantProviderKind.OpenAiCompatible));

        var reply = await provider.CompleteAsync(Req, _ct);

        Assert.Equal(new AssistantReply("hello", 3, 2), reply);
        Assert.Equal("https://example.test/v1/chat/completions", handler.Calls[0].RequestUri!.ToString());
        Assert.Equal("Bearer sk-test", handler.Calls[0].Headers.Authorization!.ToString());
        Assert.Equal("""{"model":"m1","messages":[{"role":"system","content":"be brief"},{"role":"user","content":"hi"}],"max_tokens":100}""", handler.LastBody);
    }

    [Fact]
    public async Task Anthropic_BuildsGoldenRequestAndParsesReply()
    {
        var handler = new FakeHandler((_, _) => Json("""{"content":[{"type":"text","text":"he"},{"type":"text","text":"llo"}],"usage":{"input_tokens":4,"output_tokens":1}}"""));
        var settings = new AssistantSettings(true, AssistantProviderKind.Anthropic, string.Empty, "claude-x");
        var provider = new AnthropicProvider(new(handler), settings, await StoreWithKeyAsync(AssistantProviderKind.Anthropic));

        var reply = await provider.CompleteAsync(Req, _ct);

        Assert.Equal(new AssistantReply("hello", 4, 1), reply);
        Assert.Equal("https://api.anthropic.com/v1/messages", handler.Calls[0].RequestUri!.ToString());
        Assert.Equal("sk-test", handler.Calls[0].Headers.GetValues("x-api-key").Single());
        Assert.Equal("2023-06-01", handler.Calls[0].Headers.GetValues("anthropic-version").Single());
        Assert.Equal("""{"model":"claude-x","max_tokens":100,"system":"be brief","messages":[{"role":"user","content":"hi"}]}""", handler.LastBody);
    }

    [Theory]
    [InlineData(401, AssistantErrorKind.Unauthorized)]
    [InlineData(403, AssistantErrorKind.Unauthorized)]
    [InlineData(429, AssistantErrorKind.RateLimited)]
    [InlineData(500, AssistantErrorKind.ServerError)]
    [InlineData(503, AssistantErrorKind.ServerError)]
    public async Task ErrorStatus_IsMapped(int status, AssistantErrorKind expected)
    {
        var handler = new FakeHandler((_, _) => Json("{}", (HttpStatusCode)status));
        var provider = new OpenAiCompatibleProvider(new(handler), new(true, Model: "m"), await StoreWithKeyAsync(AssistantProviderKind.OpenAiCompatible));

        var ex = await Assert.ThrowsAsync<AssistantException>(() => provider.CompleteAsync(Req, _ct));

        Assert.Equal(expected, ex.Kind);
        Assert.DoesNotContain("sk-test", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Timeout_IsMapped()
    {
        var handler = new FakeHandler((_, _) => throw new TaskCanceledException("timeout"));
        var provider = new OpenAiCompatibleProvider(new(handler), new(true, Model: "m"), await StoreWithKeyAsync(AssistantProviderKind.OpenAiCompatible));

        var ex = await Assert.ThrowsAsync<AssistantException>(() => provider.CompleteAsync(Req, _ct));

        Assert.Equal(AssistantErrorKind.Timeout, ex.Kind);
    }

    [Fact]
    public async Task BadBody_IsMapped()
    {
        var handler = new FakeHandler((_, _) => Json("not json"));
        var provider = new AnthropicProvider(new(handler), new(true, AssistantProviderKind.Anthropic, Model: "m"), await StoreWithKeyAsync(AssistantProviderKind.Anthropic));

        var ex = await Assert.ThrowsAsync<AssistantException>(() => provider.CompleteAsync(Req, _ct));

        Assert.Equal(AssistantErrorKind.BadResponse, ex.Kind);
    }

    [Fact]
    public async Task Disabled_SendsNothing()
    {
        var handler = new FakeHandler((_, _) => Json("{}"));
        var provider = new OpenAiCompatibleProvider(new(handler), new(Enabled: false, Model: "m"), await StoreWithKeyAsync(AssistantProviderKind.OpenAiCompatible));

        var ex = await Assert.ThrowsAsync<AssistantException>(() => provider.CompleteAsync(Req, _ct));

        Assert.Equal(AssistantErrorKind.Disabled, ex.Kind);
        Assert.Empty(handler.Calls);
    }

    [Fact]
    public async Task MissingKey_NeedsKeyExceptForLocal()
    {
        var handler = new FakeHandler((_, _) => Json("""{"choices":[{"message":{"content":"ok"}}]}"""));
        var remote = new OpenAiCompatibleProvider(new(handler), new(true, Model: "m"), new InMemorySecretStore());
        var ex = await Assert.ThrowsAsync<AssistantException>(() => remote.CompleteAsync(Req, _ct));
        Assert.Equal(AssistantErrorKind.NotConfigured, ex.Kind);
        Assert.Empty(handler.Calls);

        var localSettings = new AssistantSettings(true, BaseUrl: "http://localhost:11434/v1", Model: "m");
        Assert.True(localSettings.IsLocal);
        var local = new OpenAiCompatibleProvider(new(handler), localSettings, new InMemorySecretStore());
        Assert.Equal("ok", (await local.CompleteAsync(Req, _ct)).Text);
        Assert.Null(handler.Calls[0].Headers.Authorization);
    }

    [Fact]
    public async Task Settings_DefaultOff_RoundTripAndNeverContainKey()
    {
        var dir = Path.Combine(Path.GetTempPath(), "squill-tests-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var store = new JsonSettingsStore(new AppPaths(dir));
            Assert.False(AppSettings.Default.Assistant?.Enabled ?? false);
            Assert.False(AssistantSettings.Default.SendSampleRows);
            Assert.Equal(50, AssistantSettings.Default.MaxSchemaTables);

            var saved = AppSettings.Default with { Assistant = new(true, AssistantProviderKind.Anthropic, "https://x.test", "m", true, 9_999) };
            await store.SaveAsync(saved, _ct);

            var loaded = await store.LoadAsync(_ct);
            Assert.Equal(saved.Assistant! with { MaxSchemaTables = 500 }, loaded.Assistant);
            Assert.DoesNotContain("sk-", await File.ReadAllTextAsync(Path.Combine(dir, "settings.json"), _ct), StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
