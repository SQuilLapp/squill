using System.Globalization;
using Squill.Core;
using Squill.Presentation.Import;
using Squill.Presentation.Localization;

namespace Squill.Presentation.TestData;

/// <summary>The kind of value generated for a column.</summary>
public enum TestDataKind
{
    /// <summary>Chosen from the column type and name.</summary>
    Auto,

    /// <summary>Whole numbers in a range that fits the type.</summary>
    WholeNumber,

    /// <summary>Numbers honouring precision and scale.</summary>
    DecimalNumber,

    /// <summary>Lorem words within the maximum length.</summary>
    Text,

    /// <summary>A person's full name.</summary>
    Name,

    /// <summary>An e-mail address.</summary>
    Email,

    /// <summary>A city name.</summary>
    City,

    /// <summary>A phone number.</summary>
    Phone,

    /// <summary>A web address.</summary>
    Url,

    /// <summary>A date in the last five years.</summary>
    Date,

    /// <summary>A date and time in the last five years.</summary>
    Timestamp,

    /// <summary>A time of day.</summary>
    Time,

    /// <summary>True or false.</summary>
    Boolean,

    /// <summary>A random GUID.</summary>
    Uuid,

    /// <summary>A small JSON object.</summary>
    Json,

    /// <summary>A few random bytes.</summary>
    Binary,
}

/// <summary>What to generate for one column.</summary>
/// <param name="Column">The column name.</param>
public sealed record TestDataColumnSetting(string Column)
{
    /// <summary>Gets the generator, <see cref="TestDataKind.Auto"/> to choose from the column.</summary>
    public TestDataKind Kind { get; init; }

    /// <summary>Gets the share of NULLs (0 to 1) for a nullable column.</summary>
    public double NullRatio { get; init; } = 0.1;

    /// <summary>Gets a value indicating whether the column is filled; a skipped column takes its default.</summary>
    public bool Enabled { get; init; } = true;
}

/// <summary>How a table is filled.</summary>
public sealed record TestDataOptions
{
    /// <summary>Gets the seed; the same seed gives the same rows.</summary>
    public int Seed { get; init; } = 1;

    /// <summary>Gets the day the "last five years" ends on.</summary>
    public DateTime Today { get; init; } = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    /// <summary>Gets the first value of the sequence used by unique columns.</summary>
    public long UniqueStart { get; init; } = 1;

    /// <summary>Gets per-column settings; a column without one uses the defaults.</summary>
    public IReadOnlyList<TestDataColumnSetting> Settings { get; init; } = [];

    /// <summary>Gets the existing key tuples of each parent table by foreign key name (text, in the order of the key's referenced columns).</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string?[]>> ForeignKeyValues { get; init; } = new Dictionary<string, IReadOnlyList<string?[]>>();
}

/// <summary>Produces plausible rows for a table as invariant text that the import runner writes, repeatable from a seed.</summary>
public sealed class TestDataGenerator
{
    private static readonly string[] FirstNames = ["Alice", "Bruno", "Chloe", "David", "Emma", "Farid", "Grace", "Hugo", "Iris", "Jules", "Kim", "Lena", "Marc", "Nora", "Omar", "Paula"];
    private static readonly string[] LastNames = ["Martin", "Bernard", "Dubois", "Smith", "Garcia", "Muller", "Rossi", "Nguyen", "Kowalski", "Silva", "Brown", "Lopez"];
    private static readonly string[] Cities = ["Paris", "Lyon", "Berlin", "Madrid", "Rome", "Lisbon", "Dublin", "Vienna", "Oslo", "Prague", "Warsaw", "Athens"];
    private static readonly string[] Words = ["lorem", "ipsum", "dolor", "sit", "amet", "consectetur", "adipiscing", "elit", "sed", "do", "eiusmod", "tempor", "magna", "aliqua", "enim", "minim", "veniam", "nostrud"];

    private readonly SeededRandom _random;
    private readonly TestDataOptions _options;
    private readonly Plan[] _plans;
    private readonly FkPlan[] _foreignKeys;
    private long _row;

    /// <summary>Initializes a generator.</summary>
    /// <param name="table">The table to fill.</param>
    /// <param name="options">Seed, settings and parent keys.</param>
    /// <exception cref="InvalidOperationException">A required column has a type text cannot be converted to, or a required foreign key has no parent value.</exception>
    public TestDataGenerator(TableInfo table, TestDataOptions options)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(options);
        (_options, _random) = (options, new SeededRandom(options.Seed));
        var settings = options.Settings.ToDictionary(s => s.Column, StringComparer.OrdinalIgnoreCase);
        var unique = UniqueColumns(table);
        var plans = new List<Plan>();
        foreach (var column in table.Columns)
        {
            var setting = settings.GetValueOrDefault(column.Name) ?? new TestDataColumnSetting(column.Name);
            if (column.IsAutoIncrement || column.IsGenerated || !setting.Enabled)
                continue;
            var kind = setting.Kind != TestDataKind.Auto ? setting.Kind : KindFor(column);
            if (kind is null)
            {
                if (column.IsNullable || column.DefaultExpression is not null)
                    continue;
                throw new InvalidOperationException(UiText.Format("testdata.error.unsupportedType", column.Name, column.DataType));
            }

            var (length, precision, scale) = TypeArguments(column.DataType);
            var isUnique = unique.Contains(column.Name);
            plans.Add(new Plan(column, kind.Value, column.IsNullable && !isUnique ? Math.Clamp(setting.NullRatio, 0, 1) : 0, isUnique, length, precision, scale));
        }

        _plans = [.. plans];
        _foreignKeys = [.. ForeignKeysToFill(table, options.Settings).Select(ForeignKeyPlan).OfType<FkPlan>()];
        var orphan = _foreignKeys.FirstOrDefault(f => f.Values.Count == 0 && f.Indexes.Any(i => !_plans[i].Column.IsNullable));
        if (orphan is not null)
            throw new InvalidOperationException(UiText.Format("testdata.error.noParentRows", orphan.Fk.ReferencedTable, orphan.Fk.Name));
    }

    /// <summary>Gets the names of the generated columns, in row order.</summary>
    public IReadOnlyList<string> ColumnNames => [.. _plans.Select(p => p.Column.Name)];

    /// <summary>Gets the foreign keys whose columns are all filled, so parent keys must be supplied for them.</summary>
    /// <param name="table">The table to fill.</param>
    /// <param name="settings">Per-column settings (disabled columns are not filled).</param>
    /// <returns>The foreign keys to resolve.</returns>
    public static IReadOnlyList<ForeignKeyInfo> ForeignKeysToFill(TableInfo table, IReadOnlyList<TestDataColumnSetting> settings)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(settings);
        var off = settings.Where(s => !s.Enabled).Select(s => s.Column).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var byName = table.Columns.ToDictionary(c => c.Name, StringComparer.OrdinalIgnoreCase);
        return [.. table.ForeignKeys.Where(fk => fk.Columns.All(c => !off.Contains(c) && byName.TryGetValue(c, out var col) && !col.IsAutoIncrement && !col.IsGenerated))];
    }

    /// <summary>Gets the kind <see cref="TestDataKind.Auto"/> resolves to for a column.</summary>
    /// <param name="column">The column.</param>
    /// <returns>The kind, or <see langword="null"/> when text cannot be converted to the column's type.</returns>
    public static TestDataKind? KindFor(ColumnDefinition column)
    {
        ArgumentNullException.ThrowIfNull(column);
        var type = ValueConverter.ClrTypeFor(column.DataType);
        if (type is null || (type.IsArray && type != typeof(byte[])))
            return null;
        if (type == typeof(string))
        {
            var n = column.Name.ToLowerInvariant();
            return n.Contains("mail", StringComparison.Ordinal) ? TestDataKind.Email
                : n.Contains("phone", StringComparison.Ordinal) || n.Contains("mobile", StringComparison.Ordinal) ? TestDataKind.Phone
                : n.Contains("url", StringComparison.Ordinal) || n.Contains("website", StringComparison.Ordinal) ? TestDataKind.Url
                : n.Contains("city", StringComparison.Ordinal) ? TestDataKind.City
                : n.Contains("name", StringComparison.Ordinal) ? TestDataKind.Name
                : TestDataKind.Text;
        }

        if (type == typeof(short) || type == typeof(int) || type == typeof(long))
            return TestDataKind.WholeNumber;
        if (type == typeof(decimal) || type == typeof(double))
            return TestDataKind.DecimalNumber;
        if (type == typeof(bool))
            return TestDataKind.Boolean;
        if (type == typeof(DateOnly))
            return TestDataKind.Date;
        if (type == typeof(TimeOnly))
            return TestDataKind.Time;
        if (type == typeof(DateTime) || type == typeof(DateTimeOffset))
            return TestDataKind.Timestamp;
        if (type == typeof(Guid))
            return TestDataKind.Uuid;
        return type == typeof(byte[]) ? TestDataKind.Binary : TestDataKind.Json;
    }

    /// <summary>Generates the next row.</summary>
    /// <returns>One text per generated column (<see langword="null"/> is SQL NULL).</returns>
    public string?[] NextRow()
    {
        var row = new string?[_plans.Length];
        var done = new bool[_plans.Length];
        foreach (var fk in _foreignKeys)
        {
            var nullable = fk.Indexes.All(i => _plans[i].Column.IsNullable);
            var useNull = fk.Values.Count == 0 || (nullable && _random.NextDouble() < _plans[fk.Indexes[0]].NullRatio);
            var tuple = useNull ? null : fk.Values[_random.Next(fk.Values.Count)];
            for (var i = 0; i < fk.Indexes.Length; i++)
            {
                row[fk.Indexes[i]] = tuple?[i];
                done[fk.Indexes[i]] = true;
            }
        }

        for (var i = 0; i < _plans.Length; i++)
        {
            if (!done[i])
                row[i] = _plans[i].NullRatio > 0 && _random.NextDouble() < _plans[i].NullRatio ? null : Value(_plans[i]);
        }

        _row++;
        return row;
    }

    // shortcut: a composite key is not made unique as a tuple, each column on its own is; the import runner reports the rejects.
    private static HashSet<string> UniqueColumns(TableInfo table)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var c in table.Columns.Where(c => c.IsPrimaryKey))
            set.Add(c.Name);
        foreach (var i in table.Indexes.Where(i => i.IsUnique && i.Columns.Count == 1))
            set.Add(i.Columns[0]);
        foreach (var fk in table.ForeignKeys.SelectMany(f => f.Columns))
            set.Remove(fk);
        return set;
    }

    private FkPlan? ForeignKeyPlan(ForeignKeyInfo fk)
    {
        var names = ColumnNames.ToList();
        var indexes = fk.Columns.Select(c => names.FindIndex(n => string.Equals(n, c, StringComparison.OrdinalIgnoreCase))).ToArray();
        return indexes.Any(i => i < 0) ? null : new FkPlan(fk, indexes, _options.ForeignKeyValues.GetValueOrDefault(fk.Name) ?? []);
    }

    private string Value(Plan p)
    {
        var inv = CultureInfo.InvariantCulture;
        switch (p.Kind)
        {
            case TestDataKind.WholeNumber:
                if (p.IsUnique)
                    return (_options.UniqueStart + _row).ToString(inv);
                var type = ValueConverter.ClrTypeFor(p.Column.DataType);
                var max = p.Column.DataType.StartsWith("tinyint", StringComparison.OrdinalIgnoreCase) ? 100 : type == typeof(short) ? 30000 : type == typeof(long) ? 1_000_000_000 : 1_000_000;
                return _random.NextInt64(1, max + 1L).ToString(inv);
            case TestDataKind.DecimalNumber:
                var scale = Math.Clamp(p.Scale ?? (ValueConverter.ClrTypeFor(p.Column.DataType) == typeof(double) ? 3 : 2), 0, 9);
                var whole = _random.NextInt64((long)Math.Pow(10, Math.Clamp((p.Precision ?? 10) - scale, 1, 9)));
                return scale == 0 ? whole.ToString(inv) : $"{whole.ToString(inv)}.{_random.NextInt64((long)Math.Pow(10, scale)).ToString(inv).PadLeft(scale, '0')}";
            case TestDataKind.Boolean:
                return _random.Next(2) == 0 ? "false" : "true";
            case TestDataKind.Uuid:
                var bytes = new byte[16];
                _random.NextBytes(bytes);
                return new Guid(bytes).ToString();
            case TestDataKind.Date:
                return _options.Today.AddDays(-_random.Next(5 * 365)).ToString("yyyy-MM-dd", inv);
            case TestDataKind.Timestamp:
                return _options.Today.AddDays(-_random.Next(5 * 365)).AddSeconds(_random.Next(86400)).ToString("yyyy-MM-dd HH:mm:ss", inv);
            case TestDataKind.Time:
                return TimeSpan.FromSeconds(_random.Next(86400)).ToString("hh\\:mm\\:ss", inv);
            case TestDataKind.Json:
                return $"{{\"n\":{_random.Next(1000).ToString(inv)}}}";
            case TestDataKind.Binary:
                var blob = new byte[Math.Clamp(p.Length ?? 8, 1, 8)];
                _random.NextBytes(blob);
                return "0x" + Convert.ToHexString(blob);
            default:
                return Text(p);
        }
    }

    private string Text(Plan p)
    {
        var max = p.Length is > 0 ? p.Length.Value : 200;
        var suffix = p.IsUnique ? (_options.UniqueStart + _row).ToString(CultureInfo.InvariantCulture) : null;
        var text = p.Kind switch
        {
            TestDataKind.Name => $"{Pick(FirstNames)} {Pick(LastNames)}",
            TestDataKind.Email => $"{Pick(FirstNames)}.{Pick(LastNames)}{suffix}@example.com".ToLowerInvariant(),
            TestDataKind.City => Pick(Cities),
            TestDataKind.Phone => $"+33 6 {_random.Next(10, 100)} {_random.Next(10, 100)} {_random.Next(10, 100)} {_random.Next(10, 100)}",
            TestDataKind.Url => $"https://www.{Pick(Words)}{suffix}.example.com/{Pick(Words)}",
            _ => Lorem(),
        };
        if (suffix is null || p.Kind is TestDataKind.Email or TestDataKind.Url)
            return Fit(text, max);
        var room = max - suffix.Length - 1;
        return room <= 0 ? suffix[..Math.Min(max, suffix.Length)] : $"{Fit(text, room)}-{suffix}";
    }

    private string Lorem()
    {
        var text = string.Join(' ', Enumerable.Range(0, _random.Next(1, 9)).Select(_ => Pick(Words)));
        return char.ToUpperInvariant(text[0]) + text[1..];
    }

    private static string Fit(string text, int max)
    {
        var cut = text.Length <= max ? text : text[..max].TrimEnd();
        return cut.Length == 0 ? "x" : cut;
    }

    private string Pick(string[] list) => list[_random.Next(list.Length)];

    // "varchar(50)" -> (50, 50, 0); "decimal(10,2)" -> (10, 10, 2); no arguments -> all null.
    private static (int? Length, int? Precision, int? Scale) TypeArguments(string dataType)
    {
        var open = dataType.IndexOf('(', StringComparison.Ordinal);
        var close = dataType.IndexOf(')', StringComparison.Ordinal);
        if (open < 0 || close < open)
            return (null, null, null);
        var parts = dataType[(open + 1)..close].Split(',', StringSplitOptions.TrimEntries);
        if (!int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var first))
            return (null, null, null);
        return (first, first, parts.Length > 1 && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var second) ? second : 0);
    }

    private sealed record Plan(ColumnDefinition Column, TestDataKind Kind, double NullRatio, bool IsUnique, int? Length, int? Precision, int? Scale);

    private sealed record FkPlan(ForeignKeyInfo Fk, int[] Indexes, IReadOnlyList<string?[]> Values);
}
