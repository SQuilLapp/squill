namespace Squill.Platform.Files;

/// <summary>A user-chosen shortcut replacing the default of one action.</summary>
/// <param name="ActionId">The action id, such as <c>query.run</c>.</param>
/// <param name="Gesture">The gesture text, such as <c>Ctrl+Alt+R</c>.</param>
public sealed record KeymapOverride(string ActionId, string Gesture);
