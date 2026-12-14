namespace Squill.Presentation.Refactoring;

/// <summary>A SQL text that a rename can edit, with the way to write the edited text back.</summary>
/// <param name="Label">What the preview shows for the text (tab title, snippet name).</param>
/// <param name="Text">The current text.</param>
/// <param name="SaveAsync">Writes the edited text back to where it came from.</param>
public sealed record RenameDocument(string Label, string Text, Func<string, CancellationToken, ValueTask> SaveAsync);

/// <summary>A place that holds SQL texts a rename can reach; open tabs and snippets today, script files later.</summary>
public interface IRenameSource
{
    /// <summary>Gets the caption of the scope check box.</summary>
    string Name { get; }

    /// <summary>Lists the texts that exist now.</summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The texts, in display order.</returns>
    ValueTask<IReadOnlyList<RenameDocument>> ListAsync(CancellationToken ct);
}
