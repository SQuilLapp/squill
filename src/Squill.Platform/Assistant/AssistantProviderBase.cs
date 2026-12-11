using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Squill.Core;
using Squill.Platform.Secrets;

namespace Squill.Platform.Assistant;

/// <summary>Shared HTTP plumbing of the providers: opt-in check, key lookup, error mapping.</summary>
public abstract class AssistantProviderBase : IAssistantProvider
{
    private readonly HttpClient _http;
    private readonly ISecretStore _secrets;

    /// <summary>Initializes the provider.</summary>
    /// <param name="http">HTTP client; its <see cref="HttpClient.Timeout"/> bounds each call.</param>
    /// <param name="settings">Current assistant settings.</param>
    /// <param name="secrets">Secret store holding the API key.</param>
    protected AssistantProviderBase(HttpClient http, AssistantSettings settings, ISecretStore secrets)
    {
        _http = http;
        _secrets = secrets;
        Settings = settings;
    }

    /// <summary>Gets the settings the provider was created with.</summary>
    protected AssistantSettings Settings { get; }

    /// <summary>Gets a value indicating whether a call without an API key is allowed (local servers).</summary>
    protected virtual bool KeyOptional => Settings.IsLocal;

    /// <summary>Gets the endpoint used when the base URL setting is empty.</summary>
    protected abstract string DefaultBaseUrl { get; }

    /// <summary>Gets the path appended to the base URL.</summary>
    protected abstract string Path { get; }

    /// <inheritdoc/>
    public async Task<AssistantReply> CompleteAsync(AssistantRequest request, CancellationToken ct)
    {
        if (!Settings.Enabled)
        {
            throw new AssistantException(AssistantErrorKind.Disabled, "The assistant is disabled.");
        }

        if (string.IsNullOrWhiteSpace(Settings.Model))
        {
            throw new AssistantException(AssistantErrorKind.NotConfigured, "No model is configured.");
        }

        var key = await _secrets.GetAsync(SecretKeys.AssistantKey(Settings.Provider.ToString()), ct);
        if (string.IsNullOrEmpty(key) && !KeyOptional)
        {
            throw new AssistantException(AssistantErrorKind.NotConfigured, "No API key is stored.");
        }

        var baseUrl = string.IsNullOrWhiteSpace(Settings.BaseUrl) ? DefaultBaseUrl : Settings.BaseUrl;
        using var message = new HttpRequestMessage(HttpMethod.Post, baseUrl.TrimEnd('/') + Path)
        {
            Content = new StringContent(BuildBody(request), Encoding.UTF8, "application/json"),
        };
        ApplyAuth(message.Headers, key);

        try
        {
            using var response = await _http.SendAsync(message, ct);
            var body = await response.Content.ReadAsStringAsync(ct);
            if (!response.IsSuccessStatusCode)
            {
                throw MapStatus(response.StatusCode);
            }

            return ParseReply(body) ?? throw new AssistantException(AssistantErrorKind.BadResponse, "The provider reply has no text.");
        }
        catch (JsonException ex)
        {
            throw new AssistantException(AssistantErrorKind.BadResponse, "The provider reply is not valid JSON.", ex);
        }
        catch (HttpRequestException ex)
        {
            throw new AssistantException(AssistantErrorKind.Network, "The provider could not be reached.", ex);
        }
        catch (OperationCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new AssistantException(AssistantErrorKind.Timeout, "The provider did not answer in time.", ex);
        }
    }

    /// <summary>Serializes the provider-specific request body.</summary>
    /// <param name="request">The request.</param>
    /// <returns>The JSON body.</returns>
    protected abstract string BuildBody(AssistantRequest request);

    /// <summary>Adds the authentication and version headers.</summary>
    /// <param name="headers">Request headers.</param>
    /// <param name="key">API key, or <see langword="null"/> for a local server.</param>
    protected abstract void ApplyAuth(HttpRequestHeaders headers, string? key);

    /// <summary>Reads the provider-specific reply body.</summary>
    /// <param name="json">Response body.</param>
    /// <returns>The reply, or <see langword="null"/> when it holds no text.</returns>
    protected abstract AssistantReply? ParseReply(string json);

    /// <summary>Serializes a value with the source-generated metadata.</summary>
    /// <typeparam name="T">Value type.</typeparam>
    /// <param name="value">Value.</param>
    /// <param name="info">Generated type info.</param>
    /// <returns>The JSON text.</returns>
    protected static string Serialize<T>(T value, JsonTypeInfo<T> info) => JsonSerializer.Serialize(value, info);

    private static AssistantException MapStatus(HttpStatusCode status) => status switch
    {
        HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden =>
            new(AssistantErrorKind.Unauthorized, "The provider rejected the API key."),
        HttpStatusCode.TooManyRequests =>
            new(AssistantErrorKind.RateLimited, "The provider rate limit was reached."),
        _ => new(AssistantErrorKind.ServerError, $"The provider answered HTTP {(int)status}."),
    };
}
