namespace Squill.Platform.Files;

/// <summary>Remembers the user's keyboard shortcut overrides between sessions.</summary>
public interface IKeymapStore
{
    /// <summary>Reads every override.</summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The overrides, one per action; empty when none are stored.</returns>
    Task<IReadOnlyList<KeymapOverride>> ListAsync(CancellationToken ct);

    /// <summary>Stores the overrides, replacing the previous ones.</summary>
    /// <param name="entries">The overrides to keep.</param>
    /// <param name="ct">Cancellation token.</param>
    Task SaveAsync(IReadOnlyList<KeymapOverride> entries, CancellationToken ct);
}
