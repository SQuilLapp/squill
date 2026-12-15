using Squill.Platform.Files;

namespace Squill.Presentation.Keymap;

/// <summary>A gesture shared by several actions of one scope.</summary>
/// <param name="Gesture">The shared gesture.</param>
/// <param name="Scope">The scope they share.</param>
/// <param name="ActionIds">The ids of the actions that use it, at least two.</param>
public sealed record KeymapConflict(KeyGesture Gesture, KeymapScope Scope, IReadOnlyList<string> ActionIds);

/// <summary>Resolves the shortcut of every action: the defaults, replaced by the user's overrides, with conflicts reported.</summary>
/// <param name="store">Where the overrides are kept.</param>
/// <param name="macOS">Whether shortcuts are displayed the macOS way.</param>
public sealed class KeymapService(IKeymapStore store, bool macOS = false)
{
    /// <summary>Gets the actions that have a shortcut, with the keys the heads bind today.</summary>
    public static IReadOnlyList<KeymapAction> Defaults { get; } =
    [
        new("workspace.newTab", KeymapScope.Global, "Ctrl+T"),
        new("workspace.closeTab", KeymapScope.Global, "Ctrl+W"),
        new("palette.open", KeymapScope.Global, "Ctrl+K"),
        new("app.settings", KeymapScope.Global, "Ctrl+,"),
        new("workspace.toggleProperties", KeymapScope.Global, "Ctrl+Alt+P"),
        new("assistant.toggle", KeymapScope.Global, "Ctrl+Shift+I"),
        new("script.open", KeymapScope.Global, "Ctrl+O"),
        new("script.save", KeymapScope.Global, "Ctrl+S"),
        new("script.saveAs", KeymapScope.Global, "Ctrl+Shift+S"),
        new("query.run", KeymapScope.Editor, "Ctrl+Enter"),
        new("query.runAlt", KeymapScope.Editor, "F5"),
        new("query.runAll", KeymapScope.Editor, "Ctrl+Shift+Enter"),
        new("query.cancel", KeymapScope.Global, "Escape"),
        new("query.format", KeymapScope.Editor, "Ctrl+Shift+F"),
        new("query.explain", KeymapScope.Editor, "Ctrl+E"),
        new("query.analyze", KeymapScope.Editor, "Ctrl+Shift+E"),
        new("query.commit", KeymapScope.Global, "Ctrl+Alt+C"),
        new("query.rollback", KeymapScope.Global, "Ctrl+Alt+Z"),
        new("query.toggleBookmark", KeymapScope.Editor, "F11"),
        new("query.bookmarks", KeymapScope.Editor, "Shift+F11"),
        new("grid.find", KeymapScope.Grid, "Ctrl+F"),
        new("grid.followForeignKey", KeymapScope.Grid, "Ctrl+B"),
        new("query.goToDefinition", KeymapScope.Editor, "F12"),
        new("query.findUsages", KeymapScope.Editor, "Shift+F12"),
        new("query.findUsagesAlt", KeymapScope.Editor, "Alt+F7"),
        new("query.goToDefinitionInDesigner", KeymapScope.Editor, "Ctrl+Shift+B"),
        new("query.rename", KeymapScope.Editor, "Shift+F6"),
        new("grid.copyAgain", KeymapScope.Grid, "Ctrl+Shift+C"),
        new("grid.editCell", KeymapScope.Grid, "F2"),
        new("grid.clearCells", KeymapScope.Grid, "Delete"),
        new("grid.deleteRows", KeymapScope.Grid, "Ctrl+Delete"),
        new("grid.addRow", KeymapScope.Grid, "Ctrl+Insert"),
        new("grid.addRowAlt", KeymapScope.Grid, "Ctrl+Shift+N"),
        new("designer.addColumn", KeymapScope.Designer, "Ctrl+Insert"),
        new("designer.renameColumn", KeymapScope.Designer, "Shift+F6"),
        new("designer.editName", KeymapScope.Designer, "F2"),
        new("designer.moveColumnUp", KeymapScope.Designer, "Alt+Up"),
        new("designer.moveColumnDown", KeymapScope.Designer, "Alt+Down"),
        new("schema.nextDifference", KeymapScope.Compare, "F7"),
        new("schema.previousDifference", KeymapScope.Compare, "Shift+F7"),
        new("monitor.pause", KeymapScope.Monitor, "P"),
        new("monitor.terminate", KeymapScope.Monitor, "Delete"),
        new("explorer.dropTables", KeymapScope.Explorer, "Delete"),
        new("connections.test", KeymapScope.Global, "Ctrl+Enter"),
    ];

    private readonly Dictionary<string, KeymapAction> _actions = Defaults.ToDictionary(a => a.Id);
    private readonly Dictionary<string, KeyGesture> _overrides = [];

    /// <summary>Raised after any shortcut changed, so views refresh their hints.</summary>
    public event EventHandler? Changed;

    /// <summary>Reads the stored overrides; entries for unknown actions or with an unreadable or reserved gesture are ignored.</summary>
    /// <param name="ct">Cancellation token.</param>
    public async Task LoadAsync(CancellationToken ct)
    {
        _overrides.Clear();
        foreach (var o in await store.ListAsync(ct))
        {
            if (_actions.ContainsKey(o.ActionId) && KeyGesture.TryParse(o.Gesture, out var g) && !g.IsReserved)
                _overrides[o.ActionId] = g;
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Gets the effective gesture of an action.</summary>
    /// <param name="actionId">The action id.</param>
    /// <returns>The override or the default; <see langword="null"/> for an unknown action.</returns>
    public KeyGesture? Gesture(string actionId)
    {
        if (!_actions.TryGetValue(actionId, out var action))
            return null;
        return _overrides.TryGetValue(actionId, out var g) ? g : DefaultGesture(action);
    }

    /// <summary>Gets the text to show for the shortcut of an action.</summary>
    /// <param name="actionId">The action id.</param>
    /// <returns>For example <c>Ctrl+Enter</c> (<c>Cmd+Enter</c> on macOS); <see langword="null"/> for an unknown action.</returns>
    public string? Display(string actionId) => Gesture(actionId)?.Display(macOS);

    /// <summary>Tells whether a pressed gesture triggers an action in a scope.</summary>
    /// <param name="actionId">The action id.</param>
    /// <param name="gesture">The gesture the user pressed.</param>
    /// <param name="scope">Where the key was pressed; a global action matches in every scope.</param>
    /// <returns><see langword="true"/> when the action's shortcut is <paramref name="gesture"/> and it is active in <paramref name="scope"/>.</returns>
    public bool Matches(string actionId, KeyGesture gesture, KeymapScope scope) =>
        _actions.TryGetValue(actionId, out var action)
        && (action.Scope == KeymapScope.Global || action.Scope == scope)
        && Gesture(actionId) == gesture;

    /// <summary>Gets whether an action uses a shortcut other than its default.</summary>
    /// <param name="actionId">The action id.</param>
    /// <returns><see langword="true"/> when the user overrode it.</returns>
    public bool IsCustom(string actionId) => _overrides.ContainsKey(actionId);

    /// <summary>Finds every gesture used by several actions of the same scope.</summary>
    /// <returns>The conflicts; empty when each gesture is unique within its scope.</returns>
    public IReadOnlyList<KeymapConflict> Conflicts() =>
        [.. Defaults
            .GroupBy(a => (Gesture: Gesture(a.Id)!.Value, a.Scope))
            .Where(g => g.Count() > 1)
            .Select(g => new KeymapConflict(g.Key.Gesture, g.Key.Scope, [.. g.Select(a => a.Id)]))];

    /// <summary>Assigns a gesture to an action and saves it; a conflict is allowed and shows in <see cref="Conflicts"/>.</summary>
    /// <param name="actionId">The action id.</param>
    /// <param name="gesture">The new gesture.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns><see langword="false"/> when the gesture is reserved (nothing changes).</returns>
    /// <exception cref="ArgumentException">The action is unknown.</exception>
    public async Task<bool> SetAsync(string actionId, KeyGesture gesture, CancellationToken ct)
    {
        var action = _actions.GetValueOrDefault(actionId) ?? throw new ArgumentException($"Unknown action '{actionId}'.", nameof(actionId));
        if (gesture.IsReserved)
            return false;
        // Setting the default again removes the override instead of storing a copy of it.
        if (gesture == DefaultGesture(action))
            _overrides.Remove(actionId);
        else
            _overrides[actionId] = gesture;
        await SaveAsync(ct);
        return true;
    }

    /// <summary>Restores the default shortcut of an action.</summary>
    /// <param name="actionId">The action id.</param>
    /// <param name="ct">Cancellation token.</param>
    public async Task ResetAsync(string actionId, CancellationToken ct)
    {
        if (_overrides.Remove(actionId))
            await SaveAsync(ct);
    }

    /// <summary>Restores every default shortcut.</summary>
    /// <param name="ct">Cancellation token.</param>
    public async Task ResetAllAsync(CancellationToken ct)
    {
        _overrides.Clear();
        await SaveAsync(ct);
    }

    private static KeyGesture DefaultGesture(KeymapAction action) =>
        KeyGesture.TryParse(action.Default, out var g) ? g : throw new InvalidOperationException(action.Id);

    private async Task SaveAsync(CancellationToken ct)
    {
        await store.SaveAsync([.. _overrides.Select(o => new KeymapOverride(o.Key, o.Value.ToString()))], ct);
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
