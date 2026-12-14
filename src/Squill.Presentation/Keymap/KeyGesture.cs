namespace Squill.Presentation.Keymap;

/// <summary>The modifier keys of a gesture.</summary>
[Flags]
public enum GestureModifiers
{
    /// <summary>No modifier.</summary>
    None = 0,

    /// <summary>Control (Command on macOS, see <see cref="KeyGesture.Display"/>).</summary>
    Ctrl = 1,

    /// <summary>Alt (Option on macOS).</summary>
    Alt = 2,

    /// <summary>Shift.</summary>
    Shift = 4,

    /// <summary>The Windows or Command key held as a distinct modifier.</summary>
    Meta = 8,
}

/// <summary>A keyboard shortcut: modifiers plus a key name, written <c>Ctrl+Shift+F</c>.</summary>
/// <param name="Modifiers">The modifiers held.</param>
/// <param name="Key">The key name: a letter or digit in upper case, <c>F1</c>..<c>F24</c>, or a name such as <c>Enter</c>, <c>Escape</c>, <c>Insert</c>.</param>
public readonly record struct KeyGesture(GestureModifiers Modifiers, string Key)
{
    private static readonly (string Name, GestureModifiers Flag)[] ModifierNames =
        [("Ctrl", GestureModifiers.Ctrl), ("Alt", GestureModifiers.Alt), ("Shift", GestureModifiers.Shift), ("Meta", GestureModifiers.Meta)];

    private static readonly KeyGesture[] Reserved =
    [
        new(GestureModifiers.Ctrl, "C"), new(GestureModifiers.Ctrl, "V"), new(GestureModifiers.Ctrl, "Z"),
        new(GestureModifiers.None, "Escape"), new(GestureModifiers.None, "Enter"),
    ];

    /// <summary>Gets a value indicating whether the OS and the text controls own this gesture, so it cannot be assigned.</summary>
    public bool IsReserved => Array.IndexOf(Reserved, this) >= 0;

    /// <summary>Parses a gesture such as <c>Ctrl+Shift+F</c>; names are case-insensitive, <c>Cmd</c> and <c>Win</c> mean <c>Meta</c>, <c>Option</c> means <c>Alt</c>.</summary>
    /// <param name="text">The text to parse.</param>
    /// <param name="gesture">The parsed gesture.</param>
    /// <returns><see langword="true"/> when the text is a valid gesture: a key and no unknown or repeated modifier.</returns>
    public static bool TryParse(string? text, out KeyGesture gesture)
    {
        gesture = default;
        if (string.IsNullOrWhiteSpace(text))
            return false;
        var parts = text.Split('+', StringSplitOptions.TrimEntries);
        var modifiers = GestureModifiers.None;
        for (var i = 0; i < parts.Length - 1; i++)
        {
            var flag = parts[i].ToUpperInvariant() switch
            {
                "CTRL" or "CONTROL" => GestureModifiers.Ctrl,
                "ALT" or "OPTION" => GestureModifiers.Alt,
                "SHIFT" => GestureModifiers.Shift,
                "META" or "CMD" or "COMMAND" or "WIN" => GestureModifiers.Meta,
                _ => GestureModifiers.None,
            };
            if (flag == GestureModifiers.None || (modifiers & flag) != 0)
                return false;
            modifiers |= flag;
        }

        var key = parts[^1];
        if (key.Length == 0)
            return false;
        key = key.Length == 1 ? key.ToUpperInvariant() : char.ToUpperInvariant(key[0]) + key[1..].ToLowerInvariant();
        gesture = new KeyGesture(modifiers, key);
        return true;
    }

    /// <summary>Writes the gesture in its canonical invariant form, which <see cref="TryParse"/> reads back.</summary>
    /// <returns>For example <c>Ctrl+Alt+C</c>.</returns>
    public override string ToString() => Display(macOS: false);

    /// <summary>Writes the gesture as shown to the user.</summary>
    /// <param name="macOS"><see langword="true"/> to write <c>Cmd</c> for Control and <c>Option</c> for Alt.</param>
    /// <returns>For example <c>Ctrl+Shift+F</c>, or <c>Cmd+Shift+F</c> on macOS.</returns>
    public string Display(bool macOS)
    {
        List<string> parts = [];
        foreach (var (name, flag) in ModifierNames)
        {
            if ((Modifiers & flag) != 0)
                parts.Add(!macOS ? name : name switch { "Ctrl" or "Meta" => "Cmd", "Alt" => "Option", _ => name });
        }

        parts.Add(Key);
        return string.Join('+', parts);
    }
}
