namespace Squill.Platform.Assistant;

/// <summary>The HTTP API shape an assistant provider speaks.</summary>
public enum AssistantProviderKind
{
    /// <summary>Chat completions shape: OpenAI, Azure OpenAI, Mistral, and local servers such as Ollama or LM Studio.</summary>
    OpenAiCompatible,

    /// <summary>Anthropic Messages API shape.</summary>
    Anthropic,

    /// <summary>A program installed on this machine, run without a shell; the request goes to its standard input, the reply is its standard output.</summary>
    Cli,
}
