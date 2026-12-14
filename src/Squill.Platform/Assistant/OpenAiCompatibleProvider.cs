using System.Net.Http.Headers;
using System.Text.Json;
using Squill.Platform.Secrets;

namespace Squill.Platform.Assistant;

/// <summary>Chat completions provider: OpenAI, Azure OpenAI, Mistral, Ollama, LM Studio.</summary>
public sealed class OpenAiCompatibleProvider : AssistantProviderBase
{
    /// <summary>Initializes the provider.</summary>
    /// <param name="http">HTTP client.</param>
    /// <param name="settings">Current assistant settings.</param>
    /// <param name="secrets">Secret store holding the API key.</param>
    public OpenAiCompatibleProvider(HttpClient http, AssistantSettings settings, ISecretStore secrets)
        : base(http, settings, secrets)
    {
    }

    /// <inheritdoc/>
    protected override string DefaultBaseUrl => "https://api.openai.com/v1";

    /// <inheritdoc/>
    protected override string Path => "/chat/completions";

    /// <inheritdoc/>
    protected override string BuildBody(AssistantRequest request)
    {
        var messages = new List<AssistantMessage>();
        if (request.System.Length > 0)
        {
            messages.Add(new("system", request.System));
        }

        messages.AddRange(request.Messages);
        return Serialize(new OpenAiRequest(Settings.Model, messages, request.MaxOutputTokens), AssistantJsonContext.Default.OpenAiRequest);
    }

    /// <inheritdoc/>
    protected override void ApplyAuth(HttpRequestHeaders headers, string? key)
    {
        if (!string.IsNullOrEmpty(key))
        {
            headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        }
    }

    /// <inheritdoc/>
    protected override AssistantReply? ParseReply(string json)
    {
        var response = JsonSerializer.Deserialize(json, AssistantJsonContext.Default.OpenAiResponse);
        var text = response?.Choices?.FirstOrDefault()?.Message?.Content;
        return text is null ? null : new(text, response!.Usage?.PromptTokens, response.Usage?.CompletionTokens);
    }
}
