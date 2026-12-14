namespace Squill.App.WinUI.Services;

/// <summary>Maps the key names of a keymap gesture to Windows virtual-key codes and back; it names no WinUI type, so a test can run it.</summary>
internal static class KeyCodes
{
    private static readonly Dictionary<string, int> Named = new(StringComparer.Ordinal)
    {
        ["Backspace"] = 8, ["Tab"] = 9, ["Enter"] = 13, ["Escape"] = 27, ["Space"] = 32,
        ["Pageup"] = 33, ["Pagedown"] = 34, ["End"] = 35, ["Home"] = 36,
        ["Left"] = 37, ["Up"] = 38, ["Right"] = 39, ["Down"] = 40,
        ["Insert"] = 45, ["Delete"] = 46,
        [";"] = 186, ["="] = 187, [","] = 188, ["-"] = 189, ["."] = 190, ["/"] = 191, ["`"] = 192,
        ["["] = 219, ["\\"] = 220, ["]"] = 221, ["'"] = 222,
    };

    /// <summary>Tells whether a virtual-key code is a modifier key (Shift, Ctrl, Alt, Windows), which never forms a gesture alone.</summary>
    /// <param name="code">The virtual-key code.</param>
    /// <returns><see langword="true"/> for a modifier key.</returns>
    public static bool IsModifier(int code) => code is >= 16 and <= 18 or 91 or 92 or >= 160 and <= 165;

    /// <summary>Gets the gesture key name of a virtual-key code.</summary>
    /// <param name="code">The virtual-key code.</param>
    /// <returns>The name written the way <c>KeyGesture.TryParse</c> normalizes it; <see langword="null"/> for a key a gesture cannot use.</returns>
    public static string? NameOf(int code)
    {
        if (code is >= 65 and <= 90 or >= 48 and <= 57)
            return ((char)code).ToString();
        if (code is >= 112 and <= 135)
            return "F" + (code - 111);
        foreach (var (name, value) in Named)
        {
            if (value == code)
                return name;
        }

        return null;
    }

    /// <summary>Gets the virtual-key code of a gesture key name.</summary>
    /// <param name="name">The key name as written in a gesture.</param>
    /// <returns>The code; <see langword="null"/> for an unknown name.</returns>
    public static int? CodeOf(string name)
    {
        if (name.Length == 1 && name[0] is >= 'A' and <= 'Z' or >= '0' and <= '9')
            return name[0];
        if (name.Length is 2 or 3 && name[0] == 'F' && int.TryParse(name.AsSpan(1), out var n) && n is >= 1 and <= 24)
            return 111 + n;
        return Named.TryGetValue(name, out var code) ? code : null;
    }
}
