using System.Windows.Input;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using CommunityToolkit.Mvvm.Input;
using Squill.Platform.Files;
using Squill.Presentation.Keymap;
using AvaloniaGesture = Avalonia.Input.KeyGesture;
using GestureKey = Squill.Presentation.Keymap.KeyGesture;

namespace Squill.App.Avalonia.Services;

/// <summary>Connects Avalonia key events and key bindings to the <see cref="KeymapService"/>.</summary>
internal static class KeymapInput
{
    // Before the head sets the real service, the defaults apply: nothing is overridden.
    private static KeymapService _service = new(new NoStore(), OperatingSystem.IsMacOS());
    private static bool _rightAltDown;
    private static bool _tracking;

    /// <summary>Raised when the service is replaced or any shortcut changed, so views rebuild their bindings and hints.</summary>
    public static event EventHandler? Changed;

    /// <summary>Gets or sets the keymap every view reads.</summary>
    public static KeymapService Service
    {
        get => _service;
        set
        {
            _service.Changed -= OnServiceChanged;
            _service = value;
            _service.Changed += OnServiceChanged;
            Track();
            Changed?.Invoke(null, EventArgs.Empty);
        }
    }

    /// <summary>Gets the shortcut of an action as shown in menus, chips and tooltips.</summary>
    /// <param name="actionId">The action id.</param>
    /// <returns>The text, empty for an unknown action.</returns>
    public static string Display(string actionId) => _service.Display(actionId) ?? "";

    /// <summary>Writes the shortcut of an action on a chip.</summary>
    /// <param name="chip">The text block of the chip.</param>
    /// <param name="actionId">The action id.</param>
    public static void Show(TextBlock chip, string actionId) => chip.Text = Display(actionId);

    /// <summary>Builds the gesture a key press forms.</summary>
    /// <param name="e">The key event.</param>
    /// <returns>The gesture; <see langword="null"/> for a modifier key, an unnamed key, or an AltGr chord (Right Alt makes Windows hold Ctrl too, and the text it types is no shortcut).</returns>
    public static GestureKey? From(KeyEventArgs e) => From(e.Key, e.KeyModifiers, _rightAltDown);

    /// <summary>Builds the gesture of a key and the modifiers held with it.</summary>
    /// <param name="key">The pressed key.</param>
    /// <param name="modifiers">The modifiers held.</param>
    /// <param name="rightAltDown">Whether Right Alt is down.</param>
    /// <returns>The gesture; <see langword="null"/> for a modifier key, an unnamed key, or an AltGr chord.</returns>
    internal static GestureKey? From(Key key, KeyModifiers modifiers, bool rightAltDown)
    {
        if (KeyNames.NameOf(key) is not { } name)
            return null;
        if (rightAltDown && modifiers.HasFlag(KeyModifiers.Control) && modifiers.HasFlag(KeyModifiers.Alt))
            return null;
        return new GestureKey(KeyNames.ToGestureModifiers(modifiers, OperatingSystem.IsMacOS()), name);
    }

    /// <summary>Tells whether a key event triggers an action in a scope.</summary>
    /// <param name="actionId">The action id.</param>
    /// <param name="e">The key event.</param>
    /// <param name="scope">Where the key was pressed.</param>
    /// <returns><see langword="true"/> when the action's shortcut is the pressed gesture.</returns>
    public static bool Matches(string actionId, KeyEventArgs e, KeymapScope scope) =>
        From(e) is { } gesture && _service.Matches(actionId, gesture, scope);

    /// <summary>Builds the Avalonia gesture of an action's current shortcut.</summary>
    /// <param name="actionId">The action id.</param>
    /// <param name="forMenu"><see langword="true"/> for a menu hint, which keeps Control as Control (the macOS menu turns it into Command).</param>
    /// <returns>The gesture; <see langword="null"/> when the shortcut has no Avalonia key.</returns>
    public static AvaloniaGesture? Gesture(string actionId, bool forMenu = false)
    {
        if (_service.Gesture(actionId) is not { } gesture || KeyNames.KeyOf(gesture.Key) is not { } key)
            return null;
        return new AvaloniaGesture(key, KeyNames.ToKeyModifiers(gesture.Modifiers, !forMenu && OperatingSystem.IsMacOS()));
    }

    /// <summary>Runs a refresh now and after every keymap change while the control is in the visual tree.</summary>
    /// <param name="control">The control that shows the shortcut.</param>
    /// <param name="refresh">Rewrites the text or hint from <see cref="Display"/> or <see cref="Gesture"/>.</param>
    public static void Follow(Control control, Action refresh)
    {
        void OnChanged(object? sender, EventArgs e) => refresh();
        // A window is its own visual root and may never raise AttachedToVisualTree: it follows for its whole life.
        if (control is TopLevel)
            Changed += OnChanged;
        else
        {
            control.AttachedToVisualTree += (_, _) =>
            {
                Changed -= OnChanged;
                Changed += OnChanged;
                refresh();
            };
            control.DetachedFromVisualTree += (_, _) => Changed -= OnChanged;
        }

        refresh();
    }

    // Avalonia reports AltGr as Control+Alt: only a Right Alt that went down just before tells it from a real Ctrl+Alt chord.
    private static void Track()
    {
        if (_tracking)
            return;
        _tracking = true;
        InputElement.KeyDownEvent.AddClassHandler<TopLevel>((_, e) => _rightAltDown = e.Key == Key.RightAlt || (_rightAltDown && e.KeyModifiers.HasFlag(KeyModifiers.Alt)), RoutingStrategies.Tunnel, true);
        InputElement.KeyUpEvent.AddClassHandler<TopLevel>((_, e) => _rightAltDown &= e.Key != Key.RightAlt, RoutingStrategies.Tunnel, true);
    }

    private static void OnServiceChanged(object? sender, EventArgs e) => Changed?.Invoke(null, EventArgs.Empty);

    private sealed class NoStore : IKeymapStore
    {
        public Task<IReadOnlyList<KeymapOverride>> ListAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<KeymapOverride>>([]);

        public Task SaveAsync(IReadOnlyList<KeymapOverride> entries, CancellationToken ct) => Task.CompletedTask;
    }
}

/// <summary>The key bindings of one element, tied to action ids and rebuilt whenever the keymap changes.</summary>
internal sealed class KeyBindingSet
{
    private readonly InputElement _target;
    private readonly List<(string ActionId, ICommand Command)> _entries = [];
    private readonly List<KeyBinding> _built = [];

    /// <summary>Creates the set; it follows the keymap while the element is in the visual tree.</summary>
    /// <param name="target">The element that holds the bindings.</param>
    public KeyBindingSet(InputElement target)
    {
        _target = target;
        if (target is TopLevel)
        {
            KeymapInput.Changed += OnChanged;
            return;
        }

        target.AttachedToVisualTree += (_, _) =>
        {
            KeymapInput.Changed -= OnChanged;
            KeymapInput.Changed += OnChanged;
            Rebuild();
        };
        target.DetachedFromVisualTree += (_, _) => KeymapInput.Changed -= OnChanged;
    }

    /// <summary>Binds an action to code; the key is left to other handlers while <paramref name="canRun"/> is false.</summary>
    /// <param name="actionId">The action id.</param>
    /// <param name="run">Called when the shortcut is pressed.</param>
    /// <param name="canRun">Tells whether the action applies now; <see langword="null"/> means always.</param>
    public void Add(string actionId, Action run, Func<bool>? canRun = null) => Register(actionId, new RelayCommand(run, canRun ?? (() => true)));

    /// <summary>Binds an action to a command read when the key is pressed (a view-model command that changes with the active tab).</summary>
    /// <param name="actionId">The action id.</param>
    /// <param name="command">Gets the current command; <see langword="null"/> leaves the key unhandled.</param>
    /// <param name="parameter">Gets the command parameter; <see langword="null"/> for none.</param>
    public void AddCommand(string actionId, Func<ICommand?> command, Func<object?>? parameter = null) =>
        Register(actionId, new RelayCommand(
            () => command()?.Execute(parameter?.Invoke()),
            () => command()?.CanExecute(parameter?.Invoke()) == true));

    private void Register(string actionId, ICommand command)
    {
        _entries.Add((actionId, command));
        Rebuild();
    }

    private void OnChanged(object? sender, EventArgs e) => Rebuild();

    private void Rebuild()
    {
        foreach (var binding in _built)
            _target.KeyBindings.Remove(binding);
        _built.Clear();
        foreach (var (id, command) in _entries)
        {
            if (KeymapInput.Gesture(id) is not { } gesture)
                continue;
            var binding = new KeyBinding { Gesture = gesture, Command = command };
            _target.KeyBindings.Add(binding);
            _built.Add(binding);
        }
    }
}
