using Avalonia.Input;
using Squill.Presentation.Keymap;

namespace Squill.App.Avalonia.Services;

/// <summary>Maps the key names and modifiers of a keymap gesture to Avalonia's <see cref="Key"/> and <see cref="KeyModifiers"/> and back.</summary>
internal static class KeyNames
{
    private static readonly (string Name, Key Key)[] Named =
    [
        ("Backspace", Key.Back), ("Tab", Key.Tab), ("Enter", Key.Enter), ("Escape", Key.Escape), ("Space", Key.Space),
        ("Pageup", Key.PageUp), ("Pagedown", Key.PageDown), ("End", Key.End), ("Home", Key.Home),
        ("Left", Key.Left), ("Up", Key.Up), ("Right", Key.Right), ("Down", Key.Down),
        ("Insert", Key.Insert), ("Delete", Key.Delete),
        (";", Key.OemSemicolon), ("=", Key.OemPlus), (",", Key.OemComma), ("-", Key.OemMinus), (".", Key.OemPeriod),
        ("/", Key.OemQuestion), ("`", Key.OemTilde), ("[", Key.OemOpenBrackets), ("\\", Key.OemPipe), ("]", Key.OemCloseBrackets), ("'", Key.OemQuotes),
    ];

    /// <summary>Gets the gesture key name of a key.</summary>
    /// <param name="key">The pressed key.</param>
    /// <returns>The name written the way <c>KeyGesture.TryParse</c> normalizes it; <see langword="null"/> for a modifier or a key a gesture cannot use.</returns>
    public static string? NameOf(Key key)
    {
        if (key is >= Key.A and <= Key.Z)
            return ((char)('A' + (key - Key.A))).ToString();
        if (key is >= Key.D0 and <= Key.D9)
            return ((char)('0' + (key - Key.D0))).ToString();
        if (key is >= Key.F1 and <= Key.F24)
            return "F" + (key - Key.F1 + 1);
        foreach (var (name, k) in Named)
        {
            if (k == key)
                return name;
        }

        return null;
    }

    /// <summary>Gets the key of a gesture key name.</summary>
    /// <param name="name">The key name as written in a gesture.</param>
    /// <returns>The key; <see langword="null"/> for an unknown name.</returns>
    public static Key? KeyOf(string name)
    {
        if (name.Length == 1 && name[0] is >= 'A' and <= 'Z')
            return Key.A + (name[0] - 'A');
        if (name.Length == 1 && name[0] is >= '0' and <= '9')
            return Key.D0 + (name[0] - '0');
        if (name.Length is 2 or 3 && name[0] == 'F' && int.TryParse(name.AsSpan(1), out var n) && n is >= 1 and <= 24)
            return Key.F1 + (n - 1);
        foreach (var (named, key) in Named)
        {
            if (named == name)
                return key;
        }

        return null;
    }

    /// <summary>Converts gesture modifiers to key modifiers.</summary>
    /// <param name="modifiers">The gesture modifiers.</param>
    /// <param name="macOS"><see langword="true"/> to swap Control and Command: a gesture's <c>Ctrl</c> is the Command key on macOS.</param>
    /// <returns>The key modifiers.</returns>
    public static KeyModifiers ToKeyModifiers(GestureModifiers modifiers, bool macOS)
    {
        var result = KeyModifiers.None;
        if ((modifiers & GestureModifiers.Ctrl) != 0)
            result |= macOS ? KeyModifiers.Meta : KeyModifiers.Control;
        if ((modifiers & GestureModifiers.Meta) != 0)
            result |= macOS ? KeyModifiers.Control : KeyModifiers.Meta;
        if ((modifiers & GestureModifiers.Alt) != 0)
            result |= KeyModifiers.Alt;
        if ((modifiers & GestureModifiers.Shift) != 0)
            result |= KeyModifiers.Shift;
        return result;
    }

    /// <summary>Converts key modifiers to gesture modifiers.</summary>
    /// <param name="modifiers">The key modifiers held.</param>
    /// <param name="macOS"><see langword="true"/> to swap Control and Command, the inverse of <see cref="ToKeyModifiers"/>.</param>
    /// <returns>The gesture modifiers.</returns>
    public static GestureModifiers ToGestureModifiers(KeyModifiers modifiers, bool macOS)
    {
        var result = GestureModifiers.None;
        if (modifiers.HasFlag(KeyModifiers.Control))
            result |= macOS ? GestureModifiers.Meta : GestureModifiers.Ctrl;
        if (modifiers.HasFlag(KeyModifiers.Meta))
            result |= macOS ? GestureModifiers.Ctrl : GestureModifiers.Meta;
        if (modifiers.HasFlag(KeyModifiers.Alt))
            result |= GestureModifiers.Alt;
        if (modifiers.HasFlag(KeyModifiers.Shift))
            result |= GestureModifiers.Shift;
        return result;
    }
}
