using System.Text.RegularExpressions;
using Squill.Core;

namespace Squill.Sql.Analysis;

/// <summary>Finds where in a statement a provider error message points.</summary>
public static partial class ErrorPositionParser
{
    /// <summary>Maps the position found in a provider error message to an offset inside the statement.</summary>
    /// <param name="dialect">The engine that raised the error; decides which message shape is read.</param>
    /// <param name="statement">The text of the failing statement.</param>
    /// <param name="message">The provider error message.</param>
    /// <returns>The zero-based offset inside <paramref name="statement"/>; <c>0</c> (the statement start) when the message holds no usable position.</returns>
    public static int Parse(DatabaseDialect dialect, string statement, string message)
    {
        ArgumentNullException.ThrowIfNull(statement);
        ArgumentNullException.ThrowIfNull(message);
        var offset = dialect switch
        {
            DatabaseDialect.PostgreSql => FromNumber(PositionRegex().Match(message), statement) ?? 0,
            DatabaseDialect.MySql => FromLine(LineAtRegex().Match(message), statement),
            DatabaseDialect.SqlServer => FromLine(LineRegex().Match(message), statement),
            DatabaseDialect.Sqlite => FromNear(statement, message),
            _ => 0,
        };
        return Math.Clamp(offset, 0, statement.Length);
    }

    private static int? FromNumber(Match m, string statement) =>
        m.Success && int.TryParse(m.Groups[1].ValueSpan, out var n) && n >= 1 && n <= statement.Length ? n - 1 : null;

    private static int FromLine(Match m, string statement)
    {
        if (!m.Success || !int.TryParse(m.Groups[1].ValueSpan, out var line) || line < 1)
            return 0;
        var offset = 0;
        for (var i = 1; i < line; i++)
        {
            var next = statement.IndexOf('\n', offset);
            if (next < 0)
                return 0;
            offset = next + 1;
        }

        return offset;
    }

    private static int FromNear(string statement, string message)
    {
        var m = NearRegex().Match(message);
        if (!m.Success)
            return 0;
        var at = statement.IndexOf(m.Groups[1].Value, StringComparison.OrdinalIgnoreCase);
        return at < 0 ? 0 : at;
    }

    [GeneratedRegex(@"position:?\s*(\d+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PositionRegex();

    [GeneratedRegex(@"at line (\d+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LineAtRegex();

    [GeneratedRegex(@"\bline:?\s*(\d+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LineRegex();

    [GeneratedRegex("near \"([^\"]+)\"", RegexOptions.CultureInvariant)]
    private static partial Regex NearRegex();
}
