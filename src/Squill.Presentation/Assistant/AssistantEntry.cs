namespace Squill.Presentation.Assistant;

/// <summary>Who an <see cref="AssistantEntry"/> comes from.</summary>
public enum AssistantEntryKind
{
    /// <summary>What the user asked.</summary>
    User,

    /// <summary>The assistant's reply.</summary>
    Assistant,

    /// <summary>A note from the app, such as "Stopped" or a provider error.</summary>
    System,
}

/// <summary>One line of the visible conversation.</summary>
/// <param name="Kind">Who it comes from.</param>
/// <param name="Text">The plain text; for an assistant reply the whole reply.</param>
/// <param name="Blocks">The reply split into prose and SQL blocks; empty for the other kinds.</param>
/// <param name="IsPending">Whether the reply is still being waited for.</param>
/// <param name="IsError">Whether a system line reports a failure.</param>
public sealed record AssistantEntry(AssistantEntryKind Kind, string Text, IReadOnlyList<AssistantBlock> Blocks, bool IsPending = false, bool IsError = false);
