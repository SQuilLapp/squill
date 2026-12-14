using System.Globalization;

namespace Squill.Core.Schema.CrossEngine;

/// <summary>Splits a declared type such as <c>VARCHAR(20)</c> into a lower-case name and up to two numeric arguments.</summary>
internal static class TypeText
{
    /// <summary>Parses <paramref name="text"/>; a malformed argument list yields no arguments.</summary>
    internal static (string Name, int? First, int? Second) Parse(string? text)
    {
        var s = (text ?? "").Trim().ToLowerInvariant();
        var open = s.IndexOf('(', StringComparison.Ordinal);
        var close = s.LastIndexOf(')');
        if (open < 0 || close < open)
            return (Words(s), null, null);

        var args = s[(open + 1)..close].Split(',', StringSplitOptions.TrimEntries);
        int? first = int.TryParse(args[0], NumberStyles.None, CultureInfo.InvariantCulture, out var a) ? a : null;
        int? second = args.Length > 1 && int.TryParse(args[1], NumberStyles.None, CultureInfo.InvariantCulture, out var b) ? b : null;
        return (Words(s[..open] + " " + s[(close + 1)..]), first, second);
    }

    private static string Words(string s) => string.Join(' ', s.Split(' ', StringSplitOptions.RemoveEmptyEntries));
}
