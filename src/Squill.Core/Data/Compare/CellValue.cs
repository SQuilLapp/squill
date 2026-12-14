using System.Globalization;

namespace Squill.Core.Data.Compare;

/// <summary>Value semantics of data compare: numbers by value, date-times by ticks, strings ordinal, bytes by content, NULL equal to NULL.</summary>
public static class CellValue
{
    /// <summary>Total order over cell values, used for keys. NULL sorts first; strings compare ordinally.</summary>
    /// <param name="a">Left value (null or <see cref="DBNull"/> for NULL).</param>
    /// <param name="b">Right value.</param>
    /// <returns>Negative, zero or positive like <see cref="IComparable.CompareTo(object?)"/>.</returns>
    public static int Compare(object? a, object? b)
    {
        a = a is DBNull ? null : a;
        b = b is DBNull ? null : b;
        if (a is null || b is null)
        {
            return (a is null ? 0 : 1) - (b is null ? 0 : 1);
        }

        if (IsNumber(a) && IsNumber(b))
        {
            return CompareNumbers(a, b);
        }

        if (Ticks(a) is { } ta && Ticks(b) is { } tb)
        {
            return ta.CompareTo(tb);
        }

        if (a is byte[] ba && b is byte[] bb)
        {
            return ba.AsSpan().SequenceCompareTo(bb);
        }

        if (a is string sa && b is string sb)
        {
            return string.CompareOrdinal(sa, sb);
        }

        if (a.GetType() == b.GetType() && a is IComparable c)
        {
            return c.CompareTo(b);
        }

        // shortcut: values of unrelated types order by their invariant text, enough to keep the merge deterministic.
        return string.CompareOrdinal(Text(a), Text(b));
    }

    /// <summary>Whether two cell values are equal under the compare semantics.</summary>
    /// <param name="a">Left value.</param>
    /// <param name="b">Right value.</param>
    /// <returns><see langword="true"/> when <see cref="Compare"/> returns zero.</returns>
    public static bool AreEqual(object? a, object? b) => Compare(a, b) == 0;

    private static bool IsNumber(object o) =>
        o is sbyte or byte or short or ushort or int or uint or long or ulong or decimal or float or double;

    private static int CompareNumbers(object a, object b)
    {
        if (a is float or double || b is float or double)
        {
            var x = Convert.ToDouble(a, CultureInfo.InvariantCulture);
            var y = Convert.ToDouble(b, CultureInfo.InvariantCulture);
            return x.CompareTo(y);
        }

        return Convert.ToDecimal(a, CultureInfo.InvariantCulture).CompareTo(Convert.ToDecimal(b, CultureInfo.InvariantCulture));
    }

    private static long? Ticks(object o) => o switch
    {
        DateTime d => d.Ticks,
        DateTimeOffset d => d.UtcTicks,
        TimeSpan t => t.Ticks,
        _ => null,
    };

    private static string Text(object o) => Convert.ToString(o, CultureInfo.InvariantCulture) ?? string.Empty;
}
