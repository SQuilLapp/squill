namespace Squill.Platform.Assistant;

/// <summary>Opt-in settings of the AI assistant; the API key is never here but in the secret store.</summary>
/// <param name="Enabled">Whether the assistant may be used; nothing is ever sent while <see langword="false"/>.</param>
/// <param name="Provider">API shape spoken by the provider.</param>
/// <param name="BaseUrl">Base URL of the provider, for example <c>https://api.openai.com/v1</c>; empty means the provider's public default.</param>
/// <param name="Model">Free-text model name.</param>
/// <param name="SendSampleRows">Whether sample data rows may be added to the context; off by default.</param>
/// <param name="MaxSchemaTables">Maximum number of tables described in the schema context, between 1 and 500.</param>
/// <param name="CliCommand">Full path (or a name found on <c>PATH</c>) of the program run by the <see cref="AssistantProviderKind.Cli"/> provider.</param>
/// <param name="CliArguments">Argument template of that program; the only placeholder is <c>{model}</c>.</param>
/// <param name="CliTimeoutSeconds">Seconds the program may run, between 10 and 600.</param>
public sealed record AssistantSettings(
    bool Enabled = false,
    AssistantProviderKind Provider = AssistantProviderKind.OpenAiCompatible,
    string BaseUrl = "",
    string Model = "",
    bool SendSampleRows = false,
    int MaxSchemaTables = 50,
    string CliCommand = "",
    string CliArguments = "",
    int CliTimeoutSeconds = 120)
{
    /// <summary>Gets the settings used when nothing has been saved.</summary>
    public static AssistantSettings Default { get; } = new();

    /// <summary>Gets a value indicating whether the base URL points to this machine, so the UI can label the provider "local".</summary>
    public bool IsLocal => Uri.TryCreate(BaseUrl, UriKind.Absolute, out var uri) && uri.IsLoopback;

    /// <summary>Gets a value indicating whether the provider is a locally installed CLI.</summary>
    public bool IsCli => Provider == AssistantProviderKind.Cli;

    /// <summary>Gets the address requests go to: <see cref="BaseUrl"/>, or the provider's public default when it is empty.</summary>
    public string EffectiveBaseUrl => !string.IsNullOrWhiteSpace(BaseUrl)
        ? BaseUrl
        : Provider == AssistantProviderKind.Anthropic ? "https://api.anthropic.com/v1" : "https://api.openai.com/v1";

    /// <summary>Returns a copy whose numeric values are forced into their allowed range.</summary>
    /// <returns>The clamped settings.</returns>
    public AssistantSettings Clamp() => this with { MaxSchemaTables = Math.Clamp(MaxSchemaTables, 1, 500), CliTimeoutSeconds = Math.Clamp(CliTimeoutSeconds, 10, 600) };
}
