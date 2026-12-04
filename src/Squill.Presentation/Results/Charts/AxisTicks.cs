using System.Globalization;

namespace Squill.Presentation.Results.Charts;

/// <summary>Picks "nice" tick values for chart axes.</summary>
public static class AxisTicks
{
    private const double TicksPerDay = TimeSpan.TicksPerDay;

    /// <summary>Picks round values (1, 2, 5 times a power of ten) that cover a range.</summary>
    /// <param name="min">The smallest value.</param>
    /// <param name="max">The largest value.</param>
    /// <param name="target">About how many ticks are wanted.</param>
    /// <returns>Ticks from at most <paramref name="min"/> to at least <paramref name="max"/>; a single value gets a range of one unit around it.</returns>
    public static IReadOnlyList<AxisTick> Numbers(double min, double max, int target = 6)
    {
        if (!double.IsFinite(min) || !double.IsFinite(max))
            return [];
        if (max < min)
            (min, max) = (max, min);
        if (Math.Abs(max - min) <= double.Epsilon) // exact equality, spelled without ==
        {
            min -= 1;
            max += 1;
        }

        var step = NiceStep((max - min) / Math.Max(1, target - 1));
        var first = Math.Floor(min / step);
        var last = Math.Ceiling(max / step);
        var ticks = new List<AxisTick>();
        for (var i = first; i <= last; i++)
        {
            var v = Math.Round(i * step, 12);
            ticks.Add(new AxisTick(v, Format(v)));
        }

        return ticks;
    }

    /// <summary>Picks ticks at day, month or year starts inside a time range.</summary>
    /// <param name="minDay">The first instant, in days since 0001-01-01.</param>
    /// <param name="maxDay">The last instant, in days since 0001-01-01.</param>
    /// <param name="target">About how many ticks are wanted.</param>
    /// <returns>Ticks labelled <c>yyyy-MM-dd</c> (spans up to 31 days), <c>yyyy-MM</c> (up to two years) or <c>yyyy</c>; only those inside the range.</returns>
    public static IReadOnlyList<AxisTick> Dates(double minDay, double maxDay, int target = 6)
    {
        var maxValue = (double)DateTime.MaxValue.Ticks / TicksPerDay;
        minDay = Math.Clamp(minDay, 0, maxValue);
        maxDay = Math.Clamp(maxDay, minDay, maxValue);
        var span = maxDay - minDay;
        var first = new DateTime((long)(minDay * TicksPerDay));
        var ticks = new List<AxisTick>();
        if (span <= 31)
        {
            var step = Math.Max(1, (int)Math.Ceiling(span / Math.Max(1, target - 1)));
            for (var d = first.Date; Days(d) <= maxDay; d = d.AddDays(step))
            {
                if (Days(d) >= minDay)
                    ticks.Add(Tick(d, "yyyy-MM-dd"));
            }

            return ticks;
        }

        if (span <= 2 * 365)
        {
            var step = Math.Max(1, (int)Math.Ceiling(span / 30.44 / Math.Max(1, target - 1)));
            var d = new DateTime(first.Year, first.Month, 1);
            if (Days(d) < minDay)
                d = d.AddMonths(1);
            for (; Days(d) <= maxDay; d = d.AddMonths(step))
                ticks.Add(Tick(d, "yyyy-MM"));
            return ticks;
        }

        var yearStep = Math.Max(1, (int)Math.Ceiling(span / 365.25 / Math.Max(1, target - 1)));
        var year = new DateTime(first.Year, 1, 1);
        if (Days(year) < minDay)
            year = year.AddYears(1);
        for (; Days(year) <= maxDay; year = year.AddYears(yearStep))
        {
            ticks.Add(Tick(year, "yyyy"));
            if (year.Year + yearStep > 9999)
                break;
        }

        return ticks;
    }

    /// <summary>Formats an axis number the way ticks and labels are written.</summary>
    /// <param name="value">The number.</param>
    /// <returns>The invariant text without trailing zeros.</returns>
    public static string Format(double value)
    {
        var s = Math.Round(value, 10).ToString("0.##########", CultureInfo.InvariantCulture);
        return s == "-0" ? "0" : s;
    }

    private static double Days(DateTime d) => d.Ticks / TicksPerDay;

    private static AxisTick Tick(DateTime d, string format) => new(Days(d), d.ToString(format, CultureInfo.InvariantCulture));

    private static double NiceStep(double raw)
    {
        var pow = Math.Pow(10, Math.Floor(Math.Log10(raw)));
        var f = raw / pow;
        return (f <= 1 ? 1 : f <= 2 ? 2 : f <= 5 ? 5 : 10) * pow;
    }
}
