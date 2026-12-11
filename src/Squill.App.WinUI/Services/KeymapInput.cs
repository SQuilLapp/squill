using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
using Squill.Platform.Files;
using Squill.Presentation.Keymap;
using Windows.System;
using Windows.UI.Core;
using GestureKey = Squill.Presentation.Keymap.KeyGesture;

namespace Squill.App.WinUI.Services;

/// <summary>Connects WinUI key events and accelerators to the <see cref="KeymapService"/>.</summary>
internal static class KeymapInput
{
    // Before the head sets the real service, the defaults apply: nothing is overridden.
    private static KeymapService _service = new(new NoStore());

    /// <summary>Raised when the service is replaced or any shortcut changed, so views rebuild their accelerators and hints.</summary>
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
            Changed?.Invoke(null, EventArgs.Empty);
        }
    }

    /// <summary>Gets the shortcut of an action as shown in menus, chips and tooltips.</summary>
    /// <param name="actionId">The action id.</param>
    /// <returns>The text, empty for an unknown action.</returns>
    public static string Display(string actionId) => _service.Display(actionId) ?? "";

    /// <summary>Builds the gesture a key press forms, with the modifiers held now.</summary>
    /// <param name="key">The pressed key.</param>
    /// <returns>The gesture; <see langword="null"/> for a modifier key, an unnamed key, or an AltGr chord (Right Alt makes Windows hold Ctrl too, and the text it types is no shortcut).</returns>
    public static GestureKey? From(VirtualKey key)
    {
        if (KeyCodes.IsModifier((int)key) || KeyCodes.NameOf((int)key) is not { } name)
            return null;
        var ctrl = Down(VirtualKey.Control);
        if (ctrl && Down(VirtualKey.RightMenu))
            return null;
        var modifiers = GestureModifiers.None;
        if (ctrl)
            modifiers |= GestureModifiers.Ctrl;
        if (Down(VirtualKey.Menu))
            modifiers |= GestureModifiers.Alt;
        if (Down(VirtualKey.Shift))
            modifiers |= GestureModifiers.Shift;
        if (Down(VirtualKey.LeftWindows) || Down(VirtualKey.RightWindows))
            modifiers |= GestureModifiers.Meta;
        return new GestureKey(modifiers, name);
    }

    /// <summary>Tells whether a key event triggers an action in a scope.</summary>
    /// <param name="actionId">The action id.</param>
    /// <param name="e">The key event.</param>
    /// <param name="scope">Where the key was pressed.</param>
    /// <returns><see langword="true"/> when the action's shortcut is the pressed gesture.</returns>
    public static bool Matches(string actionId, KeyRoutedEventArgs e, KeymapScope scope) =>
        From(e.Key) is { } gesture && _service.Matches(actionId, gesture, scope);

    /// <summary>Builds the accelerator of an action's current shortcut.</summary>
    /// <param name="actionId">The action id.</param>
    /// <returns>The accelerator; <see langword="null"/> when the shortcut has no virtual key.</returns>
    public static KeyboardAccelerator? Accelerator(string actionId)
    {
        if (_service.Gesture(actionId) is not { } gesture || KeyCodes.CodeOf(gesture.Key) is not { } code)
            return null;
        var modifiers = VirtualKeyModifiers.None;
        if ((gesture.Modifiers & GestureModifiers.Ctrl) != 0)
            modifiers |= VirtualKeyModifiers.Control;
        if ((gesture.Modifiers & GestureModifiers.Alt) != 0)
            modifiers |= VirtualKeyModifiers.Menu;
        if ((gesture.Modifiers & GestureModifiers.Shift) != 0)
            modifiers |= VirtualKeyModifiers.Shift;
        if ((gesture.Modifiers & GestureModifiers.Meta) != 0)
            modifiers |= VirtualKeyModifiers.Windows;
        return new KeyboardAccelerator { Key = (VirtualKey)code, Modifiers = modifiers };
    }

    private static bool Down(VirtualKey key) => InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(CoreVirtualKeyStates.Down);

    private static void OnServiceChanged(object? sender, EventArgs e) => Changed?.Invoke(null, EventArgs.Empty);

    private sealed class NoStore : IKeymapStore
    {
        public Task<IReadOnlyList<KeymapOverride>> ListAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<KeymapOverride>>([]);

        public Task SaveAsync(IReadOnlyList<KeymapOverride> entries, CancellationToken ct) => Task.CompletedTask;
    }
}

/// <summary>The keyboard accelerators of one element, bound to action ids and rebuilt whenever the keymap changes.</summary>
internal sealed class AcceleratorSet
{
    private readonly FrameworkElement _target;
    private readonly List<(string ActionId, Action<KeyboardAcceleratorInvokedEventArgs> Run)> _entries = [];
    private readonly List<KeyboardAccelerator> _built = [];

    /// <summary>Creates the set; it follows the keymap while the element is in the visual tree.</summary>
    /// <param name="target">The element that holds the accelerators.</param>
    public AcceleratorSet(FrameworkElement target)
    {
        _target = target;
        target.Loaded += (_, _) =>
        {
            KeymapInput.Changed -= OnChanged;
            KeymapInput.Changed += OnChanged;
            Rebuild();
        };
        target.Unloaded += (_, _) => KeymapInput.Changed -= OnChanged;
        if (target.IsLoaded)
            KeymapInput.Changed += OnChanged;
    }

    /// <summary>Binds an action; the shortcut is read now and again after each keymap change.</summary>
    /// <param name="actionId">The action id.</param>
    /// <param name="run">Called when the shortcut is pressed; it sets <c>Handled</c> itself when it consumed the key.</param>
    public void Add(string actionId, Action<KeyboardAcceleratorInvokedEventArgs> run)
    {
        _entries.Add((actionId, run));
        Rebuild();
    }

    /// <summary>Binds an action whose run always consumes the key.</summary>
    /// <param name="actionId">The action id.</param>
    /// <param name="run">Called when the shortcut is pressed.</param>
    public void Add(string actionId, Action run) =>
        Add(actionId, args =>
        {
            run();
            args.Handled = true;
        });

    private void OnChanged(object? sender, EventArgs e) => Rebuild();

    private void Rebuild()
    {
        foreach (var accelerator in _built)
            _target.KeyboardAccelerators.Remove(accelerator);
        _built.Clear();
        foreach (var (id, run) in _entries)
        {
            if (KeymapInput.Accelerator(id) is not { } accelerator)
                continue;
            accelerator.Invoked += (_, args) => run(args);
            _target.KeyboardAccelerators.Add(accelerator);
            _built.Add(accelerator);
        }
    }
}
