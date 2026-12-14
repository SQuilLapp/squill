using System.Text;

namespace Squill.Platform.Files;

/// <summary>The text of a script file with the line ending it used on disk.</summary>
/// <param name="Text">The text with every line ending normalized to <c>\n</c>, without a byte order mark.</param>
/// <param name="LineEnding">The line ending to write back: <c>\r\n</c> or <c>\n</c>.</param>
public sealed record ScriptFileContent(string Text, string LineEnding);

/// <summary>Reads and writes <c>.sql</c> script files: byte order mark detection on load, UTF-8 without a mark on save, line endings kept.</summary>
public static class ScriptFileIo
{
    /// <summary>Reads a script file.</summary>
    /// <param name="path">Path of the file.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The normalized text and the detected line ending (the platform one when the file has no line break).</returns>
    /// <exception cref="IOException">The file cannot be read.</exception>
    public static async Task<ScriptFileContent> ReadAsync(string path, CancellationToken ct)
    {
        var bytes = await File.ReadAllBytesAsync(path, ct);
        // shortcut: UTF-32 marks are not recognized (FF FE 00 00 reads as UTF-16), upgrade if such files show up.
        var (encoding, skip) = bytes switch
        {
            [0xEF, 0xBB, 0xBF, ..] => (Encoding.UTF8, 3),
            [0xFF, 0xFE, ..] => (Encoding.Unicode, 2),
            [0xFE, 0xFF, ..] => (Encoding.BigEndianUnicode, 2),
            _ => (Encoding.UTF8, 0),
        };
        var text = encoding.GetString(bytes, skip, bytes.Length - skip);
        var ending = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : text.Contains('\n') ? "\n" : Environment.NewLine;
        return new(Normalize(text), ending);
    }

    /// <summary>Writes a script file as UTF-8 without a byte order mark.</summary>
    /// <param name="path">Path of the file.</param>
    /// <param name="text">The text, with line endings of any kind.</param>
    /// <param name="lineEnding">The line ending to write.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <exception cref="IOException">The file cannot be written.</exception>
    public static Task WriteAsync(string path, string text, string lineEnding, CancellationToken ct)
    {
        var normalized = Normalize(text);
        return File.WriteAllTextAsync(path, lineEnding == "\n" ? normalized : normalized.Replace("\n", lineEnding, StringComparison.Ordinal), new UTF8Encoding(false), ct);
    }

    /// <summary>Turns every <c>\r\n</c> into <c>\n</c>.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The text with <c>\n</c> line endings.</returns>
    public static string Normalize(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);
}
