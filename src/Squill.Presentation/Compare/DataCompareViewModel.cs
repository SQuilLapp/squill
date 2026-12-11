using System.Collections.ObjectModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Squill.Core;
using Squill.Core.Data.Compare;
using Squill.Data;
using Squill.Presentation.Localization;
using Squill.Presentation.Safety;
using Squill.Presentation.Sessions;
using Squill.Sql.Data;
using Squill.Sql.Ddl;
using Squill.Sql.Statements;
using Squill.Sql.Transactions;

namespace Squill.Presentation.Compare;

/// <summary>One compared column of the data compare tab.</summary>
public sealed partial class DataCompareColumn : ObservableObject
{
    internal DataCompareColumn(string name, bool isKey)
    {
        Name = name;
        IsKey = isKey;
        Include = true;
    }

    /// <summary>Gets the column name (as spelled in the target table).</summary>
    public string Name { get; }

    /// <summary>Gets a value indicating whether the column is part of the key; a key column always takes part in the comparison.</summary>
    public bool IsKey { get; }

    /// <summary>Gets or sets whether the values of the column are compared for rows that exist on both sides.</summary>
    [ObservableProperty]
    public partial bool Include { get; set; }
}

/// <summary>One row difference listed by the data compare tab.</summary>
/// <param name="Difference">The difference from the row comparer.</param>
/// <param name="Key">The key of the row, for example <c>id=3</c>.</param>
/// <param name="Changes">For a changed row, <c>name: a → b</c> for each differing column; empty otherwise.</param>
public sealed record DataDifferenceItem(RowDifference Difference, string Key, string Changes)
{
    /// <summary>Gets the kind of difference.</summary>
    public RowDifferenceKind Kind => Difference.Kind;
}

/// <summary>
/// The data compare tab: picks a source and a target table of the same engine, merges both tables ordered by the primary key, lists the
/// differing rows, builds the sync script and runs it on the target. Running on a production target always goes through
/// <see cref="ProductionRequestBuilder.ConfirmWriteAsync"/>.
/// </summary>
public sealed partial class DataCompareViewModel : ViewModelBase, IDisposable
{
    private readonly Func<IEnumerable<ConnectionSession>> _sessions;
    private readonly IDialogService _dialogs;
    private readonly TimeProvider _time;
    private CancellationTokenSource? _compareCts;
    private CancellationTokenSource? _runCts;
    private ConnectionSession? _targetSession;
    private CompareEndpoint? _comparedTarget;
    private TableInfo? _comparedTable;
    private List<string> _comparedColumns = [];
    private int _keyCount;
    private List<RowDifference> _differences = [];

    /// <summary>Creates the tab.</summary>
    /// <param name="sessions">Gives every open session each time the pickers refresh.</param>
    /// <param name="dialogs">Used for confirmations, errors and the save dialog.</param>
    /// <param name="time">Clock of the compare duration; defaults to <see cref="TimeProvider.System"/>.</param>
    public DataCompareViewModel(Func<IEnumerable<ConnectionSession>> sessions, IDialogService dialogs, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(sessions);
        ArgumentNullException.ThrowIfNull(dialogs);
        _sessions = sessions;
        _dialogs = dialogs;
        _time = time ?? TimeProvider.System;
        RefreshEndpoints();
    }

    /// <summary>Raised when the user closes the tab.</summary>
    public event Action<DataCompareViewModel>? CloseRequested;

    /// <summary>Gets the tab title.</summary>
    public string Title { get; } = UiText.Get("datacompare.title");

    /// <summary>Gets the session of the target, for the status bar and the colour stripe.</summary>
    public ConnectionSession? Session => _targetSession ?? Target?.Session;

    /// <summary>Gets the environment of the target, which the head turns into the tab colour.</summary>
    public ConnectionEnvironment Environment => Session?.Profile.Environment ?? ConnectionEnvironment.None;

    /// <summary>Tells whether the tab reads or would change a database of the given server.</summary>
    /// <param name="root">A session opened from a profile.</param>
    /// <returns><see langword="true"/> when the source, the target or the compared target belongs to that server.</returns>
    internal bool UsesServer(ConnectionSession root) =>
        Source?.Session.Root == root || Target?.Session.Root == root || _targetSession?.Root == root;

    // ---- pickers ----

    /// <summary>Gets everything that can be compared among the open sessions.</summary>
    public IReadOnlyList<CompareEndpoint> Sources { get; private set; } = [];

    /// <summary>Gets what the target can be: the endpoints of the source's engine.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<CompareEndpoint> Targets { get; private set; } = [];

    /// <summary>Gets or sets the source database.</summary>
    [ObservableProperty]
    public partial CompareEndpoint? Source { get; set; }

    /// <summary>Gets or sets the target database: the one a script would change.</summary>
    [ObservableProperty]
    public partial CompareEndpoint? Target { get; set; }

    /// <summary>Gets the tables of the source database.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<TableInfo> SourceTables { get; private set; } = [];

    /// <summary>Gets the tables of the target database.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<TableInfo> TargetTables { get; private set; } = [];

    /// <summary>Gets or sets the source table.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CompareCommand))]
    public partial TableInfo? SourceTable { get; set; }

    /// <summary>Gets or sets the target table.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CompareCommand))]
    public partial TableInfo? TargetTable { get; set; }

    /// <summary>Gets the task of the last table list refresh, so that callers and tests can wait for it.</summary>
    public Task TablesTask { get; private set; } = Task.CompletedTask;

    /// <summary>Re-reads the open sessions into the pickers, keeping the current choice when it still exists.</summary>
    public void RefreshEndpoints()
    {
        Sources = CompareEndpoint.List(_sessions());
        OnPropertyChanged(nameof(Sources));
        Source = Sources.FirstOrDefault(e => Same(e, Source)) ?? (Sources.Count > 0 ? Sources[0] : null);
        RefreshTargets();
    }

    /// <summary>Chooses the source for a tab opened from a given connection, and optionally the table.</summary>
    /// <param name="session">The session to compare from.</param>
    /// <param name="table">The table to select on both sides when it exists, or <see langword="null"/>.</param>
    public void SelectSource(ConnectionSession session, string? table = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (Sources.FirstOrDefault(e => e.Session == session && e.Database is null) is { } found)
        {
            Target = null;
            Source = found;
            RefreshTargets();
        }

        if (table is not null)
        {
            _wantedTable = table;
            TablesTask = LoadTablesAsync();
        }
    }

    private string? _wantedTable;

    private bool _swapping;

    /// <summary>Exchanges source and target (and the table) and discards the result, which would read backwards.</summary>
    [RelayCommand]
    private void Swap()
    {
        if (Source is not { } s || Target is not { } t || IsExecuting)
            return;
        _compareCts?.Cancel();
        _wantedTable = SourceTable?.Name;
        _swapping = true;
        Source = t;
        Target = s;
        _swapping = false;
        RefreshTargets();
        _differences = [];
        Items.Clear();
        Summary = null;
        Script = "";
        ScriptChangeCount = 0;
        ExecuteSummary = "";
        ExecuteError = "";
        FailureText = "";
        State = CompareState.Idle;
        OnPropertyChanged(nameof(Session));
        OnPropertyChanged(nameof(Environment));
        TablesTask = LoadTablesAsync();
    }

    partial void OnSourceChanged(CompareEndpoint? value)
    {
        if (_swapping)
            return;
        RefreshTargets();
        OnPropertyChanged(nameof(Session));
        TablesTask = LoadTablesAsync();
    }

    partial void OnTargetChanged(CompareEndpoint? value)
    {
        if (_swapping)
            return;
        OnPropertyChanged(nameof(Session));
        OnPropertyChanged(nameof(Environment));
        TablesTask = LoadTablesAsync();
    }

    partial void OnSourceTableChanged(TableInfo? value)
    {
        if (value is not null && TargetTables.FirstOrDefault(t => string.Equals(t.Name, value.Name, StringComparison.OrdinalIgnoreCase)) is { } same)
            TargetTable = same;
        else
            RefreshColumns();
    }

    partial void OnTargetTableChanged(TableInfo? value) => RefreshColumns();

    private void RefreshTargets()
    {
        Targets = Source is null ? [] : [.. Sources.Where(e => e.Dialect == Source.Dialect && !Same(e, Source))];
        if (Target is null || !Targets.Any(e => Same(e, Target)))
            Target = Targets.Count > 0 ? Targets[0] : null;
    }

    private static bool Same(CompareEndpoint a, CompareEndpoint? b) =>
        b is not null && a.Session == b.Session && string.Equals(a.Database, b.Database, StringComparison.OrdinalIgnoreCase);

    private static async Task<IReadOnlyList<TableInfo>> TablesOfAsync(CompareEndpoint? endpoint)
    {
        if (endpoint is null)
            return [];
        var session = await Resolve(endpoint, CancellationToken.None);
        return [.. session.Schema.Tables.Where(t => t.Kind == TableKind.Table)];
    }

    private async Task LoadTablesAsync()
    {
        try
        {
            var source = await TablesOfAsync(Source);
            var target = await TablesOfAsync(Target);
            SourceTables = source;
            TargetTables = target;
            var wanted = _wantedTable;
            _wantedTable = null;
            var pick = wanted is null ? SourceTable : source.FirstOrDefault(t => string.Equals(t.Name, wanted, StringComparison.OrdinalIgnoreCase));
            SourceTable = source.FirstOrDefault(t => t.Name == pick?.Name) ?? (source.Count > 0 ? source[0] : null);
            RefreshColumns();
        }
        catch (Exception ex)
        {
            FailureText = UiText.Format("datacompare.failed", ex.Message);
            State = CompareState.Failed;
        }
    }

    // ---- columns ----

    /// <summary>Gets the columns present in both tables; the key columns come first and are always compared.</summary>
    public ObservableCollection<DataCompareColumn> Columns { get; } = [];

    /// <summary>Gets the localized reason why the pair cannot be compared (no primary key, missing key column), empty when it can.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CompareCommand))]
    public partial string KeyProblem { get; private set; } = "";

    private void RefreshColumns()
    {
        Columns.Clear();
        KeyProblem = "";
        if (SourceTable is not { } s || TargetTable is not { } t)
            return;
        var key = t.Columns.Where(c => c.IsPrimaryKey).ToList();
        if (key.Count == 0)
        {
            KeyProblem = UiText.Format("datacompare.noKey", t.Name);
            return;
        }

        var common = t.Columns.Where(c => s.Columns.Any(o => string.Equals(o.Name, c.Name, StringComparison.OrdinalIgnoreCase))).ToList();
        if (key.Any(k => !common.Contains(k)))
        {
            KeyProblem = UiText.Format("datacompare.keyMissing", s.Name);
            return;
        }

        foreach (var c in key.Concat(common.Where(c => !c.IsPrimaryKey)))
            Columns.Add(new DataCompareColumn(c.Name, c.IsPrimaryKey));
    }

    // ---- comparing ----

    /// <summary>Gets where the comparison stands.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CompareCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExecuteScriptCommand))]
    public partial CompareState State { get; private set; }

    /// <summary>Gets the localized reason of the last failed comparison, empty otherwise.</summary>
    [ObservableProperty]
    public partial string FailureText { get; private set; } = "";

    /// <summary>Gets how long reading and comparing took.</summary>
    public TimeSpan Duration { get; private set; }

    /// <summary>Gets the listed differences, in key order.</summary>
    public ObservableCollection<DataDifferenceItem> Items { get; } = [];

    /// <summary>Gets the counts of the last comparison, or <see langword="null"/> before one.</summary>
    [ObservableProperty]
    public partial RowCompareSummary? Summary { get; private set; }

    private bool CanCompare() =>
        Source is not null && Target is not null && SourceTable is not null && TargetTable is not null
        && KeyProblem.Length == 0 && Columns.Count > 0 && State != CompareState.Comparing && !IsExecuting;

    /// <summary>Reads both tables ordered by the key and lists the differing rows.</summary>
    [RelayCommand(CanExecute = nameof(CanCompare))]
    private async Task CompareAsync()
    {
        if (Source is not { } source || Target is not { } target || SourceTable is not { } st || TargetTable is not { } tt)
            return;
        if (_compareCts is { } previous)
            await previous.CancelAsync();
        using var cts = new CancellationTokenSource();
        _compareCts = cts;
        var ct = cts.Token;
        var before = State == CompareState.Ready ? CompareState.Ready : CompareState.Idle;
        State = CompareState.Comparing;
        FailureText = "";
        var started = _time.GetTimestamp();
        try
        {
            var s = await Resolve(source, ct);
            var t = await Resolve(target, ct);
            var keys = Columns.Where(c => c.IsKey).Select(c => c.Name).ToList();
            var names = keys.Concat(Columns.Where(c => !c.IsKey && c.Include).Select(c => c.Name)).ToList();
            var keyIndexes = Enumerable.Range(0, keys.Count).ToList();
            var compareIndexes = Enumerable.Range(keys.Count, names.Count - keys.Count).ToList();
            var summary = new RowCompareSummary();
            var found = await Task.Run(async () =>
            {
                // Two readers never share one connection: when both sides live on the same one, the source is buffered first.
                IAsyncEnumerable<object?[]> sourceRows = ReferenceEquals(s.Connection, t.Connection)
                    ? (await ReadRows(s.Connection, SelectSql(source.Dialect, st, names, keys), ct).ToListAsync(ct)).ToAsyncEnumerable()
                    : ReadRows(s.Connection, SelectSql(source.Dialect, st, names, keys), ct);
                var list = new List<RowDifference>();
                await foreach (var d in RowComparer.CompareAsync(sourceRows, ReadRows(t.Connection, SelectSql(target.Dialect, tt, names, keys), ct), keyIndexes, compareIndexes, summary, cancellationToken: ct))
                    list.Add(d);
                return list;
            }, ct);
            ct.ThrowIfCancellationRequested();
            _targetSession = t;
            _comparedTarget = target;
            _comparedTable = tt;
            _comparedColumns = names;
            _keyCount = keys.Count;
            _differences = found;
            Duration = _time.GetElapsedTime(started);
            Items.Clear();
            foreach (var d in found)
                Items.Add(new DataDifferenceItem(d, KeyText(d), ChangesText(d)));
            Summary = summary;
            Script = "";
            ScriptChangeCount = 0;
            ExecuteSummary = "";
            ExecuteError = "";
            State = CompareState.Ready;
            OnPropertyChanged(nameof(Session));
            OnPropertyChanged(nameof(Environment));
        }
        catch (OperationCanceledException)
        {
            if (State == CompareState.Comparing)
                State = before;
        }
        catch (Exception ex)
        {
            FailureText = UiText.Format("datacompare.failed", ex.Message);
            State = CompareState.Failed;
        }
        finally
        {
            if (ReferenceEquals(_compareCts, cts))
                _compareCts = null;
        }
    }

    /// <summary>Stops a comparison in progress; the previous result stays.</summary>
    [RelayCommand]
    private void CancelCompare() => _compareCts?.Cancel();

    private static async Task<ConnectionSession> Resolve(CompareEndpoint endpoint, CancellationToken ct) =>
        endpoint.Database is { } db ? await endpoint.Session.OpenDatabaseAsync(db, ct) : endpoint.Session;

    private static string SelectSql(DatabaseDialect dialect, TableInfo table, IReadOnlyList<string> columns, IReadOnlyList<string> keys) =>
        $"SELECT {string.Join(", ", columns.Select(c => SqlQuoting.Quote(c, dialect)))} FROM {SqlQuoting.QualifiedName(table.Schema, table.Name, dialect)} "
        + $"ORDER BY {string.Join(", ", keys.Select(c => SqlQuoting.Quote(c, dialect)))}";

    private static async IAsyncEnumerable<object?[]> ReadRows(IDatabaseConnection connection, string sql, [EnumeratorCancellation] CancellationToken ct = default)
    {
        await using var reader = await connection.ExecuteAsync(sql, [], ct);
        while (await reader.ReadBatchAsync(500, ct) is { } batch)
        {
            foreach (var row in batch)
                yield return row;
        }
    }

    private string KeyText(RowDifference d)
    {
        var row = d.Source ?? d.Target!;
        return string.Join(", ", Enumerable.Range(0, _keyCount).Select(i => $"{_comparedColumns[i]}={Show(row[i])}"));
    }

    private string ChangesText(RowDifference d) =>
        string.Join("; ", d.ChangedColumns.Select(i => $"{_comparedColumns[i]}: {Show(d.Source![i])} → {Show(d.Target![i])}"));

    /// <summary>Gets the names of the compared columns of the last comparison, key columns first; the cells of a difference row follow this order.</summary>
    public IReadOnlyList<string> ComparedColumns => _comparedColumns;

    /// <summary>Gets how many leading <see cref="ComparedColumns"/> make up the key.</summary>
    public int KeyColumnCount => _keyCount;

    /// <summary>Formats one cell for display: <c>NULL</c>, hexadecimal bytes, or the invariant text.</summary>
    /// <param name="value">The cell value.</param>
    /// <returns>The text shown in the difference list and the detail pane.</returns>
    public static string Show(object? value) => value switch
    {
        null or DBNull => "NULL",
        byte[] bytes => "0x" + Convert.ToHexString(bytes),
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? "",
    };

    // ---- script ----

    /// <summary>Gets or sets whether rows only in the target are deleted by the script.</summary>
    [ObservableProperty]
    public partial bool IncludeDeletes { get; set; } = true;

    /// <summary>Gets the generated sync script, empty until <see cref="GenerateScriptCommand"/> ran.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExecuteScriptCommand))]
    [NotifyCanExecuteChangedFor(nameof(SaveAsCommand))]
    public partial string Script { get; private set; } = "";

    /// <summary>Gets the number of rows the script affects.</summary>
    [ObservableProperty]
    public partial int ScriptChangeCount { get; private set; }

    private bool CanGenerate() => State == CompareState.Ready && _comparedTable is not null && _differences.Count > 0;

    /// <summary>Builds the sync script of the listed differences.</summary>
    [RelayCommand(CanExecute = nameof(CanGenerate))]
    private void GenerateScript()
    {
        if (_comparedTable is not { } table || _comparedTarget is not { } target)
            return;
        var identity = target.Dialect == DatabaseDialect.SqlServer && table.Columns.Any(c => c.IsPrimaryKey && c.IsAutoIncrement);
        try
        {
            var script = DataSyncScriptBuilder.Build(target.Dialect, table.Schema, table.Name, _comparedColumns, [.. Enumerable.Range(0, _keyCount)],
                _differences, new DataSyncOptions { IncludeDeletes = IncludeDeletes, IdentityInsert = identity });
            Script = script.Text;
            ScriptChangeCount = script.ChangeCount;
            ExecuteError = "";
        }
        catch (InvalidOperationException ex)
        {
            Script = "";
            ScriptChangeCount = 0;
            ExecuteError = ex.Message;
        }
    }

    private bool CanSave() => Script.Length > 0;

    /// <summary>Saves the script in a <c>.sql</c> file chosen by the user.</summary>
    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsAsync()
    {
        var path = await _dialogs.PickSaveFileAsync(_comparedTable is { } t ? $"{t.Name}-data-sync" : "data-sync", "sql");
        if (path is null)
            return;
        try
        {
            await File.WriteAllTextAsync(path, Script, CancellationToken.None);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await _dialogs.ShowErrorAsync(UiText.Get("datacompare.title"), ex.Message);
        }
    }

    // ---- executing ----

    /// <summary>Gets whether the script is running on the target.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExecuteScriptCommand))]
    [NotifyCanExecuteChangedFor(nameof(CompareCommand))]
    public partial bool IsExecuting { get; private set; }

    /// <summary>Gets the sentence shown after a successful run.</summary>
    [ObservableProperty]
    public partial string ExecuteSummary { get; private set; } = "";

    /// <summary>Gets the engine message after a failed run or a failed script build.</summary>
    [ObservableProperty]
    public partial string ExecuteError { get; private set; } = "";

    private bool CanExecuteScript() => State == CompareState.Ready && _targetSession is not null && !IsExecuting && Script.Length > 0;

    /// <summary>Runs the script on the target; a production target asks the typed confirmation first. Success compares again.</summary>
    [RelayCommand(CanExecute = nameof(CanExecuteScript))]
    private async Task ExecuteScriptAsync()
    {
        if (_targetSession is not { } session || _comparedTarget is not { } endpoint)
            return;
        var dialect = endpoint.Dialect;
        if (ReadOnlyEngine.Reason(dialect) is { } readOnly)
        {
            ExecuteError = readOnly;
            return;
        }
        var statements = new List<string>();
        foreach (var span in SqlStatementSplitter.Split(Script, dialect))
        {
            var text = Script.Substring(span.Start, span.Length);
            var traits = StatementClassifier.Classify(text, dialect);
            // The script wraps itself in BEGIN / COMMIT; the run brackets the statements in a scope that respects the session transaction.
            if (traits.Kind != StatementKind.Empty && traits.Control is not (TransactionControl.Begin or TransactionControl.Commit or TransactionControl.Rollback))
                statements.Add(text);
        }

        if (statements.Count == 0)
            return;
        var tx = session.Transaction;
        if (session.Profile.Environment == ConnectionEnvironment.Production
            && !await ProductionRequestBuilder.ConfirmWriteAsync(_dialogs, session.Profile, ConfirmationKind.GridEdit, statements, statements.Count, endpoint.Label, tx.Mode))
            return;

        IsExecuting = true;
        ExecuteSummary = "";
        ExecuteError = "";
        var ok = false;
        using (tx.BeginOperation())
        {
            using var cts = new CancellationTokenSource();
            _runCts = cts;
            StatementScope? scope = null;
            var current = "";
            try
            {
                scope = await SqlRunner.BeginScopeAsync(session.Connection, dialect, tx, Title, cts.Token);
                foreach (var statement in statements)
                {
                    current = statement;
                    scope.Observe(current, await SqlRunner.ExecuteAsync(session.Connection, current, [], cts.Token));
                }

                await scope.CompleteAsync(cts.Token);
                scope = null;
                ok = true;
            }
            catch (Exception ex)
            {
                if (scope is not null)
                    await scope.FailAsync();
                var message = ex is OperationCanceledException ? UiText.Get("query.cancelled") : ex.Message;
                var first = current.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? current;
                ExecuteError = UiText.Format("compare.failedAt", message, first);
                await _dialogs.ShowErrorAsync(UiText.Get("compare.executeFailed"), ExecuteError);
            }
            finally
            {
                _runCts = null;
                IsExecuting = false;
            }
        }

        if (!ok)
            return;
        ExecuteSummary = UiText.FormatPlural("compare.executed", statements.Count);
        await CompareAsync();
        if (State == CompareState.Ready)
            ExecuteSummary = UiText.FormatPlural("compare.executed", statements.Count);
    }

    /// <summary>Asks the workspace to close the tab.</summary>
    [RelayCommand]
    private void Close() => CloseRequested?.Invoke(this);

    /// <summary>Cancels a comparison or a run in progress.</summary>
    public void Dispose()
    {
        _compareCts?.Cancel();
        _runCts?.Cancel();
    }
}
