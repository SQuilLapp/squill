using System.Text.Json.Serialization;

namespace Squill.Platform.Assistant;

internal sealed record OpenAiRequest(
    [property: JsonPropertyName("model")] string Model,
    [property: JsonPropertyName("messages")] IReadOnlyList<AssistantMessage> Messages,
    [property: JsonPropertyName("max_tokens")] int MaxTokens);

internal sealed record OpenAiResponse(
    [property: JsonPropertyName("choices")] List<OpenAiChoice>? Choices,
    [property: JsonPropertyName("usage")] OpenAiUsage? Usage);

internal sealed record OpenAiChoice([property: JsonPropertyName("message")] OpenAiMessage? Message);

internal sealed record OpenAiMessage([property: JsonPropertyName("content")] string? Content);

internal sealed record OpenAiUsage(
    [property: JsonPropertyName("prompt_tokens")] int? PromptTokens,
    [property: JsonPropertyName("completion_tokens")] int? CompletionTokens);

internal sealed record AnthropicRequest(
    [property: JsonPropertyName("model")] string Model,
    [property: JsonPropertyName("max_tokens")] int MaxTokens,
    [property: JsonPropertyName("system"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? System,
    [property: JsonPropertyName("messages")] IReadOnlyList<AssistantMessage> Messages);

internal sealed record AnthropicResponse(
    [property: JsonPropertyName("content")] List<AnthropicBlock>? Content,
    [property: JsonPropertyName("usage")] AnthropicUsage? Usage);

internal sealed record AnthropicBlock(
    [property: JsonPropertyName("type")] string? Type,
    [property: JsonPropertyName("text")] string? Text);

internal sealed record AnthropicUsage(
    [property: JsonPropertyName("input_tokens")] int? InputTokens,
    [property: JsonPropertyName("output_tokens")] int? OutputTokens);

/// <summary>Source-generated JSON metadata for the provider wire formats.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(OpenAiRequest))]
[JsonSerializable(typeof(OpenAiResponse))]
[JsonSerializable(typeof(AnthropicRequest))]
[JsonSerializable(typeof(AnthropicResponse))]
internal sealed partial class AssistantJsonContext : JsonSerializerContext;
