using System.Net.Http.Headers;
using System.Text.Json;
using Squill.Platform.Secrets;

namespace Squill.Platform.Assistant;

/// <summary>Anthropic Messages API provider.</summary>
public sealed class AnthropicProvider : AssistantProviderBase
{
    /// <summary>Initializes the provider.</summary>
    /// <param name="http">HTTP client.</param>
    /// <param name="settings">Current assistant settings.</param>
    /// <param name="secrets">Secret store holding the API key.</param>
    public AnthropicProvider(HttpClient http, AssistantSettings settings, ISecretStore secrets)
        : base(http, settings, secrets)
    {
    }

    /// <inheritdoc/>
    protected override bool KeyOptional => false;

    /// <inheritdoc/>
    protected override string DefaultBaseUrl => "https://api.anthropic.com/v1";

    /// <inheritdoc/>
    protected override string Path => "/messages";

    /// <inheritdoc/>
    protected override string BuildBody(AssistantRequest request) => Serialize(
        new AnthropicRequest(Settings.Model, request.MaxOutputTokens, request.System.Length > 0 ? request.System : null, request.Messages),
        AssistantJsonContext.Default.AnthropicRequest);

    /// <inheritdoc/>
    protected override void ApplyAuth(HttpRequestHeaders headers, string? key)
    {
        headers.Add("x-api-key", key);
        headers.Add("anthropic-version", "2023-06-01");
    }

    /// <inheritdoc/>
    protected override AssistantReply? ParseReply(string json)
    {
        var response = JsonSerializer.Deserialize(json, AssistantJsonContext.Default.AnthropicResponse);
        var text = string.Concat(response?.Content?.Where(b => b.Type == "text").Select(b => b.Text) ?? []);
        return text.Length == 0 ? null : new(text, response!.Usage?.InputTokens, response.Usage?.OutputTokens);
    }
}
