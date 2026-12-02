using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Squill.Core;
using Squill.Data;
using Squill.Presentation.Import;
using Squill.Presentation.Localization;
using Squill.Presentation.Sessions;
using Squill.Sql.Ddl;

namespace Squill.Presentation.TestData;

/// <summary>One column of the test data dialog: which generator it uses and how often it is NULL.</summary>
public sealed partial class TestDataColumnViewModel : ViewModelBase
{
    /// <summary>Initializes the row.</summary>
    /// <param name="column">The table column.</param>
    public TestDataColumnViewModel(ColumnDefinition column)
    {
        ArgumentNullException.ThrowIfNull(column);
        Column = column;
        IsLocked = column.IsAutoIncrement || column.IsGenerated;
        Enabled = !IsLocked;
        NullPercent = column.IsNullable ? 10 : 0;
    }

    /// <summary>Gets the table column.</summary>
    public ColumnDefinition Column { get; }

    /// <summary>Gets a value indicating whether the database fills the column (identity, generated), so it is never written.</summary>
    public bool IsLocked { get; }

    /// <summary>Gets a value indicating whether the share of NULLs can be set.</summary>
    public bool CanBeNull => Column.IsNullable;

    /// <summary>Gets or sets a value indicating whether the column is filled.</summary>
    [ObservableProperty]
    public partial bool Enabled { get; set; }

    /// <summary>Gets or sets the generator; <see cref="TestDataKind.Auto"/> picks one from the type and the name.</summary>
    [ObservableProperty]
    public partial TestDataKind Kind { get; set; }

    /// <summary>Gets or sets the percentage of NULLs, 0 to 100.</summary>
    [ObservableProperty]
    public partial int NullPercent { get; set; }

    internal TestDataColumnSetting ToSetting() => new(Column.Name) { Kind = Kind, NullRatio = Math.Clamp(NullPercent, 0, 100) / 100.0, Enabled = Enabled && !IsLocked };
}

/// <summary>Fills a table with generated rows through <see cref="ImportRunner"/>: same batching, transaction, rejects and production confirmation.</summary>
public sealed partial class TestDataViewModel : ViewModelBase, IDisposable
{
    /// <summary>The most parent keys read per foreign key.</summary>
    public const int MaxParentKeys = 100_000;

    /// <summary>The most rows one run generates.</summary>
    public const int MaxRows = 1_000_000;

    private const int PreviewSize = 10;
    private readonly ConnectionSession _session;
    private readonly IDialogService _dialogs;
    private readonly IUiDispatcher _dispatcher;
    private readonly TimeProvider _time;
    private Dictionary<string, IReadOnlyList<string?[]>>? _keys;
    private CancellationTokenSource? _runCts;

    /// <summary>Initializes the view-model.</summary>
    /// <param name="session">The session that receives the rows.</param>
    /// <param name="table">The table to fill.</param>
    /// <param name="dialogs">Asks the production confirmation.</param>
    /// <param name="dispatcher">Receives the progress reports; <see langword="null"/> runs them inline.</param>
    /// <param name="time">The clock, for tests.</param>
    public TestDataViewModel(ConnectionSession session, TableInfo table, IDialogService dialogs, IUiDispatcher? dispatcher = null, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(dialogs);
        (_session, Table, _dialogs, _dispatcher, _time) = (session, table, dialogs, dispatcher ?? new ImmediateDispatcher(), time ?? TimeProvider.System);
        Columns = [.. table.Columns.Select(c => new TestDataColumnViewModel(c))];
    }

    /// <summary>Gets the table to fill.</summary>
    public TableInfo Table { get; }

    /// <summary>Gets the window title.</summary>
    public string Title => UiText.Format("testdata.title", Table.Name);

    /// <summary>Gets the name of the connection that receives the rows.</summary>
    public string ConnectionName => _session.Profile.Name;

    /// <summary>Gets the localized generator names, in <see cref="TestDataKind"/> order, for the generator combo box.</summary>
    /// <returns>One label per generator.</returns>
    public static IReadOnlyList<string> KindLabels() => [.. Enum.GetValues<TestDataKind>().Select(KindLabel)];

    private static string KindLabel(TestDataKind kind) => kind switch
    {
        TestDataKind.Auto => UiText.Get("testdata.kind.Auto"),
        TestDataKind.WholeNumber => UiText.Get("testdata.kind.WholeNumber"),
        TestDataKind.DecimalNumber => UiText.Get("testdata.kind.DecimalNumber"),
        TestDataKind.Text => UiText.Get("testdata.kind.Text"),
        TestDataKind.Name => UiText.Get("testdata.kind.Name"),
        TestDataKind.Email => UiText.Get("testdata.kind.Email"),
        TestDataKind.City => UiText.Get("testdata.kind.City"),
        TestDataKind.Phone => UiText.Get("testdata.kind.Phone"),
        TestDataKind.Url => UiText.Get("testdata.kind.Url"),
        TestDataKind.Date => UiText.Get("testdata.kind.Date"),
        TestDataKind.Timestamp => UiText.Get("testdata.kind.Timestamp"),
        TestDataKind.Time => UiText.Get("testdata.kind.Time"),
        TestDataKind.Boolean => UiText.Get("testdata.kind.Boolean"),
        TestDataKind.Uuid => UiText.Get("testdata.kind.Uuid"),
        TestDataKind.Json => UiText.Get("testdata.kind.Json"),
        TestDataKind.Binary => UiText.Get("testdata.kind.Binary"),
        _ => kind.ToString(),
    };

    /// <summary>Gets one row per table column.</summary>
    public IReadOnlyList<TestDataColumnViewModel> Columns { get; }

    /// <summary>Gets the names of the previewed columns.</summary>
    public ObservableCollection<string> PreviewHeaders { get; } = [];

    /// <summary>Gets the first generated rows (<see langword="null"/> shows as NULL).</summary>
    public ObservableCollection<string?[]> PreviewRows { get; } = [];

    /// <summary>Gets or sets the rows to generate, 1 to 1,000,000.</summary>
    [ObservableProperty]
    public partial int RowCount { get; set; } = 1000;

    /// <summary>Gets or sets the seed; the same seed gives the same rows.</summary>
    [ObservableProperty]
    public partial int Seed { get; set; } = 1;

    /// <summary>Gets the problem that stops a preview or a run, or an empty text.</summary>
    [ObservableProperty]
    public partial string Error { get; private set; } = string.Empty;

    /// <summary>Gets the outcome of the last run.</summary>
    [ObservableProperty]
    public partial string Summary { get; private set; } = string.Empty;

    /// <summary>Gets a value indicating whether a run is in progress.</summary>
    [ObservableProperty]
    public partial bool IsRunning { get; private set; }

    /// <summary>Gets the rows inserted so far.</summary>
    [ObservableProperty]
    public partial long Inserted { get; private set; }

    /// <summary>Gets the rows rejected so far.</summary>
    [ObservableProperty]
    public partial long Rejected { get; private set; }

    /// <summary>Gets the result of the last run.</summary>
    [ObservableProperty]
    public partial ImportResult? Result { get; private set; }

    /// <summary>Cancels a run in progress.</summary>
    public void Dispose() => _runCts?.Cancel();

    partial void OnRowCountChanged(int value)
    {
        var clamped = Math.Clamp(value, 1, MaxRows);
        if (clamped != value)
            RowCount = clamped;
    }

    /// <summary>Generates the first rows again from the current settings.</summary>
    /// <returns>A task that completes when the preview is refreshed.</returns>
    [RelayCommand]
    public async Task RefreshPreviewAsync()
    {
        PreviewHeaders.Clear();
        PreviewRows.Clear();
        if (await CreateGeneratorAsync(CancellationToken.None).ConfigureAwait(true) is not { } generator)
            return;
        foreach (var name in generator.ColumnNames)
            PreviewHeaders.Add(name);
        for (var i = 0; i < Math.Min(PreviewSize, RowCount); i++)
            PreviewRows.Add(generator.NextRow());
    }

    /// <summary>Generates the rows into a temporary CSV file and inserts them through the import runner.</summary>
    /// <returns>A task that completes when the run ends; failures are reported in <see cref="Summary"/>.</returns>
    [RelayCommand]
    public async Task GenerateAsync()
    {
        if (IsRunning)
            return;
        (Result, Summary, Inserted, Rejected) = (null, string.Empty, 0, 0);
        _runCts = new CancellationTokenSource();
        IsRunning = true;
        var dir = Directory.CreateTempSubdirectory("squill-testdata-").FullName;
        try
        {
            if (await CreateGeneratorAsync(_runCts.Token).ConfigureAwait(true) is not { } generator)
                return;
            var path = Path.Combine(dir, Table.Name + ".csv");
            var names = generator.ColumnNames;
            var rows = RowCount;
            await Task.Run(() => WriteCsv(path, generator, rows), _runCts.Token).ConfigureAwait(true);
            var job = new ImportJob(_session, Table, ImportMapper.AutoMap(names, Table.Columns), ImportFormat.Default, CsvOptions.Default, path, new ImportOptions());
            var result = await new ImportRunner(_dialogs, _time)
                .RunAsync(job, new Sink(p => _dispatcher.Post(() => (Inserted, Rejected) = (p.Inserted, p.Rejected))), _runCts.Token).ConfigureAwait(true);
            (Inserted, Rejected, Result) = (result.Inserted, result.Rejected, result);
            Summary = result.Completed switch
            {
                ImportOutcome.Completed => UiText.Format("import.summary.completed", result.Inserted, result.Rejected, result.Elapsed.ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture)),
                ImportOutcome.Cancelled => UiText.Format("import.summary.cancelled", result.Inserted),
                ImportOutcome.StoppedOnError => UiText.Format("import.summary.stopped", result.Inserted, result.Error ?? string.Empty),
                _ => UiText.Format("import.summary.failed", result.Error ?? string.Empty),
            };
        }
        catch (OperationCanceledException)
        {
            Summary = UiText.Format("import.summary.cancelled", Inserted);
        }
        finally
        {
            IsRunning = false;
            _runCts.Dispose();
            _runCts = null;
            TryDelete(dir);
        }
    }

    /// <summary>Cancels the run after the current batch.</summary>
    [RelayCommand]
    public void Cancel() => _runCts?.Cancel();

    private static void WriteCsv(string path, TestDataGenerator generator, int rows)
    {
        using var writer = new StreamWriter(path, false, new UTF8Encoding(false));
        writer.WriteLine(string.Join(',', generator.ColumnNames.Select(Quote)));
        for (var i = 0; i < rows; i++)
            writer.WriteLine(string.Join(',', generator.NextRow().Select(v => v is null ? string.Empty : Quote(v))));
    }

    private static string Quote(string field) =>
        field.AsSpan().IndexOfAny(",\"\r\n") < 0 ? field : '"' + field.Replace("\"", "\"\"", StringComparison.Ordinal) + '"';

    // The rejects file, if any, stays in the folder; otherwise the folder goes.
    private static void TryDelete(string dir)
    {
        try
        {
            foreach (var file in Directory.GetFiles(dir, "*.csv").Where(f => !f.EndsWith(".rejets.csv", StringComparison.Ordinal)))
                File.Delete(file);
            if (Directory.GetFileSystemEntries(dir).Length == 0)
                Directory.Delete(dir);
        }
        catch (IOException)
        {
        }
    }

    private async Task<TestDataGenerator?> CreateGeneratorAsync(CancellationToken ct)
    {
        Error = string.Empty;
        var settings = Columns.Select(c => c.ToSetting()).ToList();
        try
        {
            _keys ??= await ReadParentKeysAsync(TestDataGenerator.ForeignKeysToFill(Table, settings), ct).ConfigureAwait(true);
            return new TestDataGenerator(Table, new TestDataOptions
            {
                Seed = Seed,
                Today = _time.GetUtcNow().UtcDateTime.Date,
                Settings = settings,
                ForeignKeyValues = _keys,
            });
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Error = ex.Message.Split('\n')[0].Trim();
            return null;
        }
    }

    // Reads each parent's existing keys once, capped; a parent that cannot be read stops the preview with its message.
    private async Task<Dictionary<string, IReadOnlyList<string?[]>>> ReadParentKeysAsync(IReadOnlyList<ForeignKeyInfo> foreignKeys, CancellationToken ct)
    {
        var dialect = _session.Profile.Dialect;
        var keys = new Dictionary<string, IReadOnlyList<string?[]>>();
        foreach (var fk in foreignKeys)
        {
            var columns = string.Join(", ", fk.ReferencedColumns.Select(c => SqlQuoting.Quote(c, dialect)));
            var from = SqlQuoting.QualifiedName(fk.ReferencedSchema, fk.ReferencedTable, dialect);
            var sql = dialect switch
            {
                DatabaseDialect.SqlServer => $"SELECT TOP {MaxParentKeys} {columns} FROM {from}",
                DatabaseDialect.Oracle => $"SELECT {columns} FROM {from} WHERE ROWNUM <= {MaxParentKeys}",
                DatabaseDialect.Informix => $"SELECT FIRST {MaxParentKeys} {columns} FROM {from}",
                _ => $"SELECT {columns} FROM {from} LIMIT {MaxParentKeys}",
            };
            var list = new List<string?[]>();
            await using var reader = await _session.Connection.ExecuteAsync(sql, [], ct).ConfigureAwait(false);
            while (await reader.ReadBatchAsync(1000, ct).ConfigureAwait(false) is { } batch)
            {
                list.AddRange(batch.Where(r => r.All(v => v is not null)).Select(r => r.Select(Text).ToArray()));
            }

            keys[fk.Name] = list;
        }

        return keys;
    }

    private static string? Text(object? value) => value switch
    {
        null => null,
        byte[] bytes => "0x" + Convert.ToHexString(bytes),
        bool b => b ? "true" : "false",
        DateTime d => d.ToString("yyyy-MM-dd HH:mm:ss.FFFFFFF", CultureInfo.InvariantCulture),
        DateOnly d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString(),
    };

    private sealed class Sink(Action<ImportProgress> report) : IProgress<ImportProgress>
    {
        public void Report(ImportProgress value) => report(value);
    }
}
