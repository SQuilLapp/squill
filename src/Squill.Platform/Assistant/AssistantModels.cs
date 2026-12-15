namespace Squill.Platform.Assistant;

/// <summary>One message of a conversation sent to the assistant.</summary>
/// <param name="Role">Either <c>user</c> or <c>assistant</c>.</param>
/// <param name="Content">Message text.</param>
public sealed record AssistantMessage(string Role, string Content);

/// <summary>A completion request.</summary>
/// <param name="System">System instructions, or an empty string.</param>
/// <param name="Messages">The conversation, oldest first.</param>
/// <param name="MaxOutputTokens">Upper bound of the generated tokens.</param>
public sealed record AssistantRequest(string System, IReadOnlyList<AssistantMessage> Messages, int MaxOutputTokens = 1024);

/// <summary>A completion reply.</summary>
/// <param name="Text">Generated text.</param>
/// <param name="InputTokens">Prompt tokens, when the provider reports them.</param>
/// <param name="OutputTokens">Generated tokens, when the provider reports them.</param>
public sealed record AssistantReply(string Text, int? InputTokens, int? OutputTokens);

/// <summary>Why an assistant call failed.</summary>
public enum AssistantErrorKind
{
    /// <summary>The assistant is disabled in the settings; nothing was sent.</summary>
    Disabled,

    /// <summary>The provider needs an API key that is not stored, or the model is empty.</summary>
    NotConfigured,

    /// <summary>The provider rejected the key (HTTP 401 or 403).</summary>
    Unauthorized,

    /// <summary>The provider throttled the call (HTTP 429).</summary>
    RateLimited,

    /// <summary>The provider failed (HTTP 5xx) or answered another error status.</summary>
    ServerError,

    /// <summary>The call timed out.</summary>
    Timeout,

    /// <summary>The provider could not be reached.</summary>
    Network,

    /// <summary>The provider answered with a body that is not the expected shape.</summary>
    BadResponse,

    /// <summary>The CLI program could not be found or started.</summary>
    CommandNotFound,

    /// <summary>The CLI program exited with a non-zero code.</summary>
    CommandFailed,
}

/// <summary>An assistant call failed; the message never contains the API key.</summary>
public sealed class AssistantException : Exception
{
    /// <summary>Initializes the exception.</summary>
    /// <param name="kind">Failure category.</param>
    /// <param name="message">Description.</param>
    /// <param name="inner">Underlying exception, if any.</param>
    public AssistantException(AssistantErrorKind kind, string message, Exception? inner = null)
        : base(message, inner) => Kind = kind;

    /// <summary>Gets the failure category.</summary>
    public AssistantErrorKind Kind { get; }
}

/// <summary>Sends one completion request to an AI provider.</summary>
public interface IAssistantProvider
{
    /// <summary>Asks the provider for a completion; the call only happens on a user action.</summary>
    /// <param name="request">The request.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The reply.</returns>
    /// <exception cref="AssistantException">The assistant is disabled or not configured, or the call failed.</exception>
    Task<AssistantReply> CompleteAsync(AssistantRequest request, CancellationToken ct);
}
