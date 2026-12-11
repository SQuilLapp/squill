using System.Collections;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using ClickHouse.Client.Numerics;

namespace Squill.Data.ClickHouse;

/// <summary>Converts <c>ClickHouse.Client</c> values to what a grid cell holds.</summary>
internal static class ClickHouseValues
{
    /// <summary>The CLR type a column's cells have after <see cref="Convert"/>.</summary>
    /// <param name="driverType">Type reported by the driver for the column.</param>
    /// <returns>The cell type.</returns>
    public static Type CellType(Type driverType) =>
        driverType == typeof(ClickHouseDecimal) ? typeof(decimal)
        : driverType == typeof(string) || !IsComposite(driverType) ? driverType
        : typeof(string);

    private static bool IsComposite(Type type) =>
        type.IsArray || typeof(ITuple).IsAssignableFrom(type) || typeof(IDictionary).IsAssignableFrom(type);

    /// <summary>Converts one non-null driver value.</summary>
    /// <param name="value">Value read from the driver.</param>
    /// <returns>A <see cref="decimal"/> when a <c>ClickHouseDecimal</c> fits, else its invariant text; arrays, tuples and maps as ClickHouse text; other values unchanged.</returns>
    public static object Convert(object value)
    {
        if (value is ClickHouseDecimal d)
        {
            try
            {
                return d.ToDecimal(CultureInfo.InvariantCulture);
            }
            catch (OverflowException)
            {
                return d.ToString(CultureInfo.InvariantCulture);
            }
        }

        return value is Array or ITuple or IDictionary ? Format(value) : value;
    }

    private static string Format(object? value)
    {
        switch (value)
        {
            case null:
            case DBNull:
                return "NULL";
            case string s:
                return "'" + s.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("'", "\\'", StringComparison.Ordinal) + "'";
            case ClickHouseDecimal d:
                return d.ToString(CultureInfo.InvariantCulture);
            case IDictionary map:
                var pairs = new List<string>();
                foreach (DictionaryEntry e in map)
                    pairs.Add(Format(e.Key) + ": " + Format(e.Value));
                return "{" + string.Join(", ", pairs) + "}";
            case Array array:
                return "[" + string.Join(", ", array.Cast<object?>().Select(Format)) + "]";
            case ITuple tuple:
                var items = new StringBuilder("(");
                for (var i = 0; i < tuple.Length; i++)
                    items.Append(i == 0 ? "" : ", ").Append(Format(tuple[i]));
                return items.Append(')').ToString();
            case DateTime dt:
                return "'" + dt.ToString("yyyy-MM-dd HH:mm:ss.FFFFFFF", CultureInfo.InvariantCulture) + "'";
            case IFormattable f:
                return f.ToString(null, CultureInfo.InvariantCulture);
            default:
                return value.ToString() ?? string.Empty;
        }
    }
}
