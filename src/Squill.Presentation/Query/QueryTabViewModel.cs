using System.Globalization;
using System.Collections.ObjectModel;
using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Squill.Core;
using Squill.Core.Plans;
using Squill.Core.Transactions;
using Squill.Data;
using Squill.Platform.Files;
using Squill.Platform.Settings;
using Squill.Platform.Storage;
using Squill.Presentation.Editing;
using Squill.Presentation.Localization;
using Squill.Presentation.Editor;
using Squill.Presentation.Plans;
using Squill.Presentation.Safety;
using Squill.Presentation.Results;
using Squill.Presentation.Sessions;
using Squill.Sql.Analysis;
using Squill.Sql.Completion;
using Squill.Sql.Functions;
using Squill.Sql.Editing;
using Squill.Sql.Formatting;
using Squill.Sql.Transactions;
using Squill.Sql.Plans;

namespace Squill.Presentation.Query;

/// <summary>Runs the statements of an editor on a session and exposes the grids and messages they produce.</summary>
public sealed partial class QueryTabViewModel : ViewModelBase
{
    private static readonly TimeSpan DiagnosticsDelay = TimeSpan.FromMilliseconds(250);

    private static readonly string[] SchemaChangingKeywords = ["CREATE", "ALTER", "DROP"];

    private readonly ConnectionSession _session;
    private readonly ISqlEditor _editor;
    private CancellationTokenSource? _diagnosticsCts;
    private int _textVersion;
    private readonly IQueryHistoryStore _history;
    private readonly ISettingsStore _settings;
    private readonly IUiDispatcher _dispatcher;
    private readonly IDialogService _dialogs;
    private readonly TimeProvider _time;
    private KeywordCase _keywordCase = KeywordCase.Upper;
    private DateTimeOffset _keywordCaseLoadedAt;
    private Action? _cancel;
    private string _baselineText;
    private PlanTabViewModel? _planTab;

    // Outcome of the statement RunStatementAsync ran last; read by RunScriptAsync for the report.
    private long? _stmtRows;
    private string _stmtError = "";
    private bool _stmtSkipped;

    // Grids kept by the running script (-1 outside a script: no cap).
    private int _scriptGrids = -1;
    private bool _scriptGridsDropped;

    /// <summary>Gets or sets what a whole-script run does when a statement fails; <see langword="null"/> uses <see cref="AppSettings.ScriptErrorPolicy"/>.</summary>
    public ScriptRunPolicy? ScriptPolicy { get; set; }

    /// <summary>Raised with a DML script that a result editor wants opened in a new query tab.</summary>
    public event Action<string>? ScriptRequested;

    /// <summary>Raised when the user follows a foreign key from a result cell; the workspace opens a tab for the request.</summary>
    public event Action<FollowRequest>? FollowRequested;

    internal void RequestScript(string script) => ScriptRequested?.Invoke(script);

    /// <summary>Raised with the plan tab of this query tab when a plan was produced; the same instance each time, its content replaced.</summary>
    public event Action<PlanTabViewModel>? PlanReady;

    /// <summary>Creates the tab and wires the editor with the dialect, completion, hover and diagnostics of the session.</summary>
    /// <param name="session">The session the statements run on.</param>
    /// <param name="editor">The editor holding the script.</param>
    /// <param name="history">Receives one entry per executed statement.</param>
    /// <param name="settings">Provides the grid row limit.</param>
    /// <param name="dispatcher">Used by the grids to raise change notifications on the UI thread.</param>
    /// <param name="dialogs">Used to report failures that are not statement errors.</param>
    /// <param name="time">Clock that dates the keyword-case refresh; defaults to <see cref="TimeProvider.System"/>.</param>
    public QueryTabViewModel(
        ConnectionSession session,
        ISqlEditor editor,
        IQueryHistoryStore history,
        ISettingsStore settings,
        IUiDispatcher dispatcher,
        IDialogService dialogs,
        TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(editor);
        ArgumentNullException.ThrowIfNull(history);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(dialogs);
        _session = session;
        _editor = editor;
        _history = history;
        _settings = settings;
        _dispatcher = dispatcher;
        _dialogs = dialogs;
        _time = time ?? TimeProvider.System;
        _baselineText = editor.Text;
        _bookmarkText = editor.Text;

        _ = LoadKeywordCaseAsync();
        _keywordCaseLoadedAt = _time.GetUtcNow();
        editor.SetDialect(session.Profile.Dialect);
        editor.SetCompletionProvider(new SessionCompletionProvider(session, CurrentKeywordCase));
        editor.SetHoverProvider(r => SqlHoverProvider.GetHover(r with { Schema = session.Schema }) is { } h ? h with { Markdown = IssueText.Format(h.Code, h.Args, h.Markdown) } : null);
        editor.TextChanged += (_, _) =>
        {
            _textVersion++;
            ShiftBookmarks();
            UpdateDiagnosticsDebounced();
            RefreshPlanState();
        };
        editor.CaretChanged += (_, _) => RefreshPlanState();
        _session.Transaction.PropertyChanged += (_, _) => NotifyTransactionCommands();
        UpdateDiagnostics();
        RefreshPlanState();
    }

    /// <summary>Gets the transaction of the session, shared with every other tab of it; the heads bind to it directly.</summary>
    public SessionTransaction Transaction => _session.Transaction;

    /// <summary>Gets whether <see cref="CommitCommand"/> can run: a transaction is open and nothing else runs on the session.</summary>
    public bool CanCommit => !IsRunning && Transaction.CanCommit;

    /// <summary>Gets whether <see cref="RollbackCommand"/> can run: a transaction is open or failed and nothing else runs on the session.</summary>
    public bool CanRollback => !IsRunning && Transaction.CanRollback;

    /// <summary>Gets the session the statements run on.</summary>
    public ConnectionSession Session => _session;

    /// <summary>Gets the editor holding the script.</summary>
    public ISqlEditor Editor => _editor;

    /// <summary>Gets or sets the AI assistant of this tab, set by the head when it offers one; <see langword="null"/> hides the palette actions.</summary>
    public Assistant.AssistantViewModel? Assistant { get; set; }

    /// <summary>Gets the statement that failed in the last run of this tab with its engine error, or <see langword="null"/> when the last statement succeeded.</summary>
    public Assistant.AssistantFailure? LastFailure { get; private set; }

    /// <summary>Gets whether the script text changed since the tab was opened or last run; for a tab bound to a file, since the file was loaded or saved.</summary>
    public bool IsModified => FilePath is null ? _editor.Text != _baselineText : ScriptFileIo.Normalize(_editor.Text) != _savedText;

    /// <summary>Gets or sets the tab title.</summary>
    [ObservableProperty]
    public partial string Title { get; set; } = UiText.Get("tab.untitled");

    /// <summary>Gets whether a run is in progress.</summary>
    [ObservableProperty]
    public partial bool IsRunning { get; private set; }

    partial void OnIsRunningChanged(bool value)
    {
        RefreshPlanState();
        NotifyTransactionCommands();
    }

    private void NotifyTransactionCommands()
    {
        OnPropertyChanged(nameof(CanCommit));
        OnPropertyChanged(nameof(CanRollback));
        CommitCommand.NotifyCanExecuteChanged();
        RollbackCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Gets whether <see cref="ExplainCommand"/> can produce a plan now: the engine reads plans, the statement under the caret is explainable and nothing is running.</summary>
    [ObservableProperty]
    public partial bool CanExplain { get; private set; }

    /// <summary>Gets whether <see cref="AnalyzeCommand"/> can produce a plan now (it executes the statement, so only read-only ones qualify).</summary>
    [ObservableProperty]
    public partial bool CanAnalyze { get; private set; }

    /// <summary>Gets the tooltip text saying why <see cref="CanExplain"/> is false, empty when the statement is fine.</summary>
    [ObservableProperty]
    public partial string ExplainDisabledReason { get; private set; } = "";

    /// <summary>Gets the tooltip text saying why <see cref="CanAnalyze"/> is false, empty when the statement is fine.</summary>
    [ObservableProperty]
    public partial string AnalyzeDisabledReason { get; private set; } = "";

    /// <summary>Gets the duration of the last run.</summary>
    [ObservableProperty]
    public partial TimeSpan Elapsed { get; private set; }

    /// <summary>Gets a one-line summary of the last run.</summary>
    [ObservableProperty]
    public partial string StatusText { get; private set; } = UiText.Get("query.ready");

    /// <summary>Gets the results of the last run, in statement order.</summary>
    public ObservableCollection<ResultViewModel> Results { get; } = [];

    /// <summary>Gets whether any result holds uncommitted grid edits.</summary>
    public bool HasPendingChanges => Results.Any(r => r.HasPendingChanges);

    /// <summary>Gets or sets the result currently shown.</summary>
    [ObservableProperty]
    public partial ResultViewModel? SelectedResult { get; set; }

    /// <summary>Reads the schema again and refreshes the diagnostics; completion reads the new schema on its next request.</summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the schema is replaced.</returns>
    public async Task RefreshSchemaAsync(CancellationToken ct)
    {
        await _session.RefreshSchemaAsync(ct);
        UpdateDiagnostics();
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task RunAsync() => ExecuteAsync(RunTarget.Resolve(_editor, _session.Profile.Dialect));

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task RunAllAsync() => ExecuteAsync(RunTarget.RunAll(_editor, _session.Profile.Dialect), RunTarget.RunAllSpans(_editor, _session.Profile.Dialect));

    [RelayCommand]
    private async Task FormatDocumentAsync(CancellationToken ct)
    {
        var old = _editor.Text;
        var settings = await _settings.LoadAsync(ct);
        var formatted = SqlFormatter.Format(old, _session.Profile.Dialect, FormatOptions.Default with { KeywordCase = settings.FormatterKeywordCase });
        if (formatted == old)
            return;
        var caret = _editor.CaretOffset;
        _editor.Text = formatted;
        _editor.CaretOffset = (int)((long)caret * formatted.Length / Math.Max(old.Length, 1));
    }

    [RelayCommand]
    private void Cancel() => _cancel?.Invoke();

    /// <summary>Commits the transaction of the session and writes a <c>COMMIT</c> history entry.</summary>
    [RelayCommand(CanExecute = nameof(CanCommit))]
    private async Task CommitAsync()
    {
        if (!CanCommit || !await ConfirmCommitAsync())
            return;
        await RunControlAsync(true);
    }

    /// <summary>Rolls the transaction of the session back and writes a <c>ROLLBACK</c> history entry.</summary>
    [RelayCommand(CanExecute = nameof(CanRollback))]
    private async Task RollbackAsync()
    {
        if (CanRollback)
            await RunControlAsync(false);
    }

    /// <summary>Switches the session between auto-commit and manual transactions.</summary>
    /// <param name="mode">The mode to switch to.</param>
    [RelayCommand]
    private async Task SetModeAsync(TransactionMode mode)
    {
        if (mode == TransactionMode.AutoCommit && !await TransactionPrompt.ResolveAsync(_session, _dialogs, _history, "tx.ask.switchMode", CancellationToken.None))
            return;

        try
        {
            await Transaction.SetModeAsync(mode, CancellationToken.None);
        }
        catch (InvalidOperationException ex)
        {
            StatusText = ex.Message;
        }
    }

    // A declined commit leaves everything open; the close dialog of P15-14 is itself the confirmation and does not come through here.
    private async ValueTask<bool> ConfirmCommitAsync()
    {
        if (_session.Profile.Environment != ConnectionEnvironment.Production)
            return true;
        var request = ProductionRequestBuilder.ForCommit(_session.Profile, Transaction.Journal, Transaction.PendingCount);
        return (await _dialogs.ConfirmProductionAsync(request)).Confirmed;
    }

    /// <summary>Asks the production confirmation for a run; returns <see langword="null"/> when declined, else whether the statements must run in a new manual transaction.</summary>
    private async Task<bool?> ConfirmRunAsync(IReadOnlyList<string> statements, Dictionary<string, ParameterValue> values, CancellationToken ct)
    {
        var requirement = ProductionGuard.Evaluate(_session.Profile, statements);
        if (!requirement.Required)
            return false;
        long? estimate = null;
        if (statements.Count == 1 && !ParameterScanner.HasPositional(statements[0], _session.Profile.Dialect))
        {
            var original = statements[0];
            var dialect = _session.Profile.Dialect;
            List<QueryParameter> parameters = [];
            foreach (var name in ParameterScanner.Scan(original, dialect))
                parameters.Add(new QueryParameter(name, values.TryGetValue(name, out var v) ? v.Bound : null));
            estimate = (await ImpactEstimator.EstimateAsync(_session, ParameterScanner.Rewrite(original, dialect), parameters, ct))?.Rows;
        }

        var request = ProductionRequestBuilder.ForRun(_session.Profile, statements, requirement, Transaction.Mode, estimate);
        if (!Transaction.IsSupported)
            request = request with { ShowTransactionOption = false, TransactionOptionLocked = false };
        var answer = await _dialogs.ConfirmProductionAsync(request);
        if (!answer.Confirmed)
            return null;
        return answer.UseTransaction && request.ShowTransactionOption && Transaction.Mode == TransactionMode.AutoCommit;
    }

    private async Task RunControlAsync(bool commit)
    {
        IsRunning = true;
        try
        {
            if (await TransactionPrompt.FinishAsync(_session, _history, commit, CancellationToken.None) is { } ex)
            {
                StatusText = ex.Message;
                AddResult(ResultViewModel.ForMessage(NextTitle(), ex.Message, _dialogs));
            }
            else
            {
                StatusText = UiText.Get(commit ? "tx.committed" : "tx.rolledBack");
            }
        }
        finally
        {
            IsRunning = false;
        }
    }

    /// <summary>Shows the estimated plan of the statement under the caret; the statement is not executed. A plan is not a run and writes no history entry.</summary>
    [RelayCommand]
    private Task ExplainAsync() => RunPlanAsync(PlanMode.Estimated);

    /// <summary>Shows the actual plan of the statement under the caret; the statement is executed (read-only statements only, in a rolled-back transaction where the engine allows). A plan is not a run and writes no history entry.</summary>
    [RelayCommand]
    private Task AnalyzeAsync() => RunPlanAsync(PlanMode.Actual);

    private string PlanStatement()
    {
        var statements = RunTarget.Resolve(_editor, _session.Profile.Dialect);
        return statements.Count > 0 ? statements[0] : "";
    }

    private void RefreshPlanState()
    {
        var support = _session.PlanSupport;
        var eligibility = PlanEligibility.Evaluate(PlanStatement(), _session.Profile.Dialect);
        ExplainDisabledReason = !support.CanExplain ? UiText.Get("plan.unavailable.engine") : eligibility.ExplainReasonCode is { } e ? UiText.Get(e) : "";
        AnalyzeDisabledReason = !support.CanExplain ? UiText.Get("plan.unavailable.engine")
            : !support.CanAnalyze ? UiText.Get(PlanMessageCodes.ReasonNoAnalyze)
            : eligibility.AnalyzeReasonCode is { } a ? UiText.Get(a) : "";
        CanExplain = !IsRunning && ExplainDisabledReason.Length == 0;
        CanAnalyze = !IsRunning && AnalyzeDisabledReason.Length == 0;
    }

    private async Task RunPlanAsync(PlanMode mode)
    {
        if (IsRunning)
            return;
        if (_session.Transaction.State == TransactionState.Failed)
        {
            StatusText = UiText.Get("tx.failed");
            return;
        }

        RefreshPlanState();
        var dialect = _session.Profile.Dialect;
        var original = PlanStatement();
        var reason = mode == PlanMode.Estimated ? ExplainDisabledReason : AnalyzeDisabledReason;
        if (reason.Length > 0)
        {
            StatusText = reason;
            return;
        }

        if (ParameterScanner.HasPositional(original, dialect))
        {
            StatusText = UiText.Get("query.positionalUnsupported");
            return;
        }

        if (mode == PlanMode.Actual
            && _session.Profile.Environment == ConnectionEnvironment.Production
            && !await _dialogs.ConfirmAsync(UiText.Get("plan.analyze.confirm.title"), UiText.Get("plan.analyze.confirm.message")))
            return;
        IsRunning = true;
        using var operation = _session.Transaction.BeginOperation();
        StatusText = UiText.Get("query.running");
        using var cts = new CancellationTokenSource();
        _cancel = cts.Cancel;
        try
        {
            var values = await PromptValuesAsync([original], cts.Token);
            if (values is null)
                throw new OperationCanceledException();
            original = ExpandVariables([original], values)[0];
            var sql = ParameterScanner.Rewrite(original, dialect);
            List<QueryParameter> parameters = [];
            foreach (var name in ParameterScanner.Scan(original, dialect))
                parameters.Add(new QueryParameter(name, values.TryGetValue(name, out var v) ? v.Bound : null));
            var (plan, message) = await LoadPlanAsync(sql, parameters, mode, cts.Token);
            if (_planTab is null)
                _planTab = new PlanTabViewModel(this, plan, sql, parameters, mode, message);
            else
                _planTab.Update(plan, sql, parameters, mode, message);
            StatusText = plan.StatusLine;
            PlanReady?.Invoke(_planTab);
        }
        catch (OperationCanceledException)
        {
            StatusText = UiText.Get("query.cancelled");
        }
        catch (PlanUnavailableException ex)
        {
            StatusText = UnavailableText(ex);
        }
        catch (Exception ex)
        {
            AddResult(ResultViewModel.ForMessage(NextTitle(), ex.Message, _dialogs));
            StatusText = ex.Message;
        }
        finally
        {
            _cancel = null;
            IsRunning = false;
        }
    }

    internal static string UnavailableText(PlanUnavailableException ex) =>
        ex.ReasonCode switch
        {
            "engine" => UiText.Get("plan.unavailable.engine"),
            "permission" => UiText.Get("plan.unavailable.permission"),
            "version" => UiText.Get("plan.unavailable.version"),
            "parameters" => UiText.Get("plan.unavailable.parameters"),
            _ => ex.Message,
        };

    /// <summary>Reads a plan; an engine output that cannot be parsed becomes a plan holding only the raw text, shown in text mode.</summary>
    internal async Task<(PlanViewModel Plan, string Message)> LoadPlanAsync(string statement, IReadOnlyList<QueryParameter> parameters, PlanMode mode, CancellationToken ct)
    {
        try
        {
            return (PlanViewModel.Create(await _session.ExplainAsync(statement, parameters, mode, ct)), "");
        }
        catch (PlanParseException ex)
        {
            var root = new PlanNode(0, UiText.Get("plan.raw"), PlanNodeKind.Other, null, null, null, null, null, null, null, null, null, [], [], false, []);
            var raw = new QueryPlan(_session.Profile.Dialect, mode, statement, root, [], [], null, null, null, false, PlanSourceFormat.Text, ex.SourceText);
            var vm = PlanViewModel.Create(raw);
            vm.ViewMode = PlanViewMode.Text;
            return (vm, ex.Message);
        }
    }

    private async Task ExecuteAsync(IReadOnlyList<string> statements, IReadOnlyList<TextRange>? spans = null)
    {
        if (IsRunning || statements.Count == 0)
            return;
        if (Transaction.IsBusy)
        {
            StatusText = UiText.Get("tx.busy");
            return;
        }

        if (HasPendingChanges && !await _dialogs.ConfirmAsync(UiText.Get("query.run.title"), UiText.Get("query.run.discardChanges")))
            return;
        _baselineText = _editor.Text;
        IsRunning = true;
        using var operation = Transaction.BeginOperation();
        foreach (var old in Results)
            old.Release();
        Results.Clear();
        SelectedResult = null;
        SetLastRun(null);
        StatusText = UiText.Get("query.running");
        var clock = Stopwatch.StartNew();
        using var cts = new CancellationTokenSource();
        _cancel = cts.Cancel;
        try
        {
            var maxRows = (await _settings.LoadAsync(cts.Token)).MaxGridRows;
            var values = await PromptValuesAsync(statements, cts.Token);
            if (values is null)
                throw new OperationCanceledException();
            statements = ExpandVariables(statements, values);
            if (await ConfirmRunAsync(statements, values, cts.Token) is not { } switchToManual)
                throw new OperationCanceledException();
            if (switchToManual)
                await Transaction.SetModeAsync(TransactionMode.Manual, cts.Token);
            var completed = spans is { Count: > 1 }
                ? await RunScriptAsync(statements, spans, maxRows, values, cts.Token)
                : await RunStatementsAsync(statements, maxRows, values, RunMode.Run, cts.Token);
            StatusText = completed == statements.Count
                ? UiText.FormatPlural("query.completed", completed, clock.Elapsed.TotalSeconds.ToString("0.###", UiText.Culture))
                : UiText.FormatPlural("query.failedAfter", completed);
            if (completed == statements.Count && IsRefreshable(statements))
                SetLastRun(new LastRun(statements, new Dictionary<string, ParameterValue>(values)));
        }
        catch (OperationCanceledException)
        {
            StatusText = UiText.Get("query.cancelled");
        }
        finally
        {
            Elapsed = clock.Elapsed;
            _cancel = null;
            IsRunning = false;
            AutoRefreshAfterRun();
        }
    }

    private async Task<bool> RunStatementAsync(string original, int maxRows, Dictionary<string, ParameterValue> values, RunMode mode, CancellationToken ct)
    {
        var dialect = _session.Profile.Dialect;
        if (ParameterScanner.HasPositional(original, dialect))
        {
            _stmtError = UiText.Get("query.positionalUnsupported");
            AddResult(ResultViewModel.ForMessage(NextTitle(), _stmtError, _dialogs));
            return false;
        }

        var sql = ParameterScanner.Rewrite(original, dialect);
        List<QueryParameter> parameters = [];
        foreach (var name in ParameterScanner.Scan(original, dialect))
            parameters.Add(new QueryParameter(name, values.TryGetValue(name, out var v) ? v.Bound : null));
        var clock = Stopwatch.StartNew();
        long? rows = null;
        var succeeded = false;
        _stmtRows = null;
        _stmtError = "";
        LastFailure = null;
        Assistant?.NotifyFailureChanged();
        _stmtSkipped = false;
        var traits = StatementClassifier.Classify(original, dialect);
        try
        {
            var tx = Transaction;
            if (tx.State == TransactionState.Failed && traits.Control is not (TransactionControl.Rollback or TransactionControl.RollbackToSavepoint))
            {
                _stmtError = UiText.Get("tx.failed");
                _stmtSkipped = true;
                AddResult(ResultViewModel.ForMessage(NextTitle(), _stmtError, _dialogs));
                return false;
            }

            if (traits.CannotRunInTransaction && tx.State != TransactionState.None)
            {
                _stmtError = UiText.Format("tx.cannotRun", traits.Kind.ToString().ToUpperInvariant());
                AddResult(ResultViewModel.ForMessage(NextTitle(), _stmtError, _dialogs));
                return false;
            }

            if (traits.ImplicitCommit && tx.State != TransactionState.None
                && !await _dialogs.ConfirmAsync(UiText.Get("tx.implicitCommit.title"), UiText.Get("tx.implicitCommit.message")))
                throw new OperationCanceledException();
            await tx.EnsureOpenAsync(traits, ct);
            var reader = await _session.Connection.ExecuteAsync(sql, parameters, ct);
            try
            {
                var title = NextTitle();
                List<(ResultViewModel Result, StreamingGridDataSource Grid)> sets = [];
                if (reader.Columns.Count == 0)
                {
                    await reader.ReadBatchAsync(1, ct); // drivers report the count only once the command is drained
                    var affected = reader.RecordsAffected;
                    rows = affected >= 0 ? affected : null;
                    AddResult(ResultViewModel.ForMessage(title, affected >= 0 ? UiText.FormatPlural("query.rowsAffected", (int)Math.Min(affected, int.MaxValue)) : UiText.Get("query.commandCompleted"), _dialogs));
                }
                else if (_scriptGrids >= ScriptReportViewModel.MaxKeptGrids)
                {
                    long counted = 0;
                    do
                    {
                        while (await reader.ReadBatchAsync(1000, ct) is { } batch)
                            counted += batch.Length;
                    }
                    while (await reader.NextResultAsync(ct));

                    rows = counted;
                    _scriptGridsDropped = true;
                }
                else
                {
                    do
                    {
                        if (reader.Columns.Count == 0)
                            continue;
                        var grid = new StreamingGridDataSource(reader, maxRows, _dispatcher, disposeReader: false);
                        var result = ResultViewModel.ForGrid(title, grid, _dialogs, _dispatcher);
                        result.Dialect = _session.Profile.Dialect;
                        AddResult(result);
                        if (_scriptGrids >= 0)
                            _scriptGrids++;
                        await grid.StartAsync(ct);
                        sets.Add((result, grid));
                    }
                    while (await reader.NextResultAsync(ct));

                    rows = sets.Count > 0 ? sets[0].Grid.RowCount : null;
                    if (sets.Count == 1)
                        AttachEditor(sets[0].Result, sets[0].Grid, original);
                    for (var i = 0; i < sets.Count && sets.Count > 1; i++)
                    {
                        sets[i].Result.SetReadOnly(UiText.Get("query.notEditableSets"));
                        sets[i].Result.SetTitle(UiText.Format("results.setOf", title, i + 1, sets.Count));
                    }
                }

                if (reader.Messages.Count > 0)
                    AddResult(ResultViewModel.ForMessages(UiText.Get("results.messages"), string.Join(Environment.NewLine, reader.Messages), _dialogs));
            }
            finally
            {
                await reader.DisposeAsync();
            }

            succeeded = true;
            Transaction.ObserveSuccess(original, traits, rows ?? 0, Title);
            if (traits.MayChangeTransaction)
                await Transaction.ResyncAsync(ct);
            if (IsSchemaChange(original))
                await RefreshAfterSchemaChangeAsync();
            return true;
        }
        catch (OperationCanceledException)
        {
            if (Transaction.State != TransactionState.None)
                await Transaction.ResyncAsync(CancellationToken.None);
            throw;
        }
        catch (Exception ex)
        {
            _stmtError = ex.Message;
            LastFailure = new(original, ex.Message);
            Assistant?.NotifyFailureChanged();
            AddResult(ResultViewModel.ForFailure(NextTitle(), ex.Message, _dialogs));
            await Transaction.ObserveFailureAsync(ex, traits, CancellationToken.None);
            return false;
        }
        finally
        {
            _stmtRows = rows;
            if (mode == RunMode.Run)
                await _history.AppendAsync(new HistoryEntry(DateTimeOffset.UtcNow, _session.Profile.Id, original, succeeded, rows, clock.Elapsed), CancellationToken.None);
        }
    }

    private void AttachEditor(ResultViewModel result, StreamingGridDataSource grid, string original)
    {
        try
        {
            var (source, _) = EditableSourceAnalyzer.MapSource(original, _session.Profile.Dialect, _session.Schema, grid.Columns);
            result.SetSource(source, _session.Schema);
            result.ServerStats = source is null ? null : (column, ct) => ServerStatisticsAsync(source, grid, column, ct);
            result.FollowRequested += request => FollowRequested?.Invoke(request);
            var verdict = EditableSourceAnalyzer.Analyze(original, _session.Profile.Dialect, _session.Schema, grid.Columns);
            if (verdict.Target is null)
            {
                var reasonKey = "query.readOnly." + verdict.Reason;
                result.SetReadOnly(verdict.Reason is null ? UiText.Get("query.notEditable") : UiText.Format(reasonKey, verdict.Argument));
                return;
            }

            var editable = new EditableGridDataSource(grid, verdict.Target);
            var editor = new ResultEditorViewModel(editable, verdict.Target, _session, _dialogs, () => IsRunning, Title);
            editor.ScriptRequested += script => ScriptRequested?.Invoke(script);
            result.SetEditor(editor);
        }
        catch (Exception)
        {
            result.SetReadOnly(UiText.Get("query.analysisFailed"));
        }
    }

    // The aggregates of one mapped column over the whole source table, through the session connection.
    private async Task<ServerStatistics?> ServerStatisticsAsync(SourceMapping source, StreamingGridDataSource grid, int column, CancellationToken ct)
    {
        if (source.Columns.FirstOrDefault(c => c.ResultOrdinal == column) is not { } mapped)
            return null;
        var numeric = ColumnStatistics.IsNumeric(grid.Columns[column].ClrType);
        var sql = ColumnStatistics.ServerQuery(source.Table.Schema, source.Table.Name, mapped.Definition.Name, _session.Profile.Dialect, numeric);
        using var operation = _session.Transaction.BeginOperation();
        await using var reader = await _session.Connection.ExecuteAsync(sql, [], ct);
        var rows = await reader.ReadAllAsync(1, ct);
        if (rows.Count == 0)
            return null;
        var r = rows[0];
        return new ServerStatistics(Convert.ToInt64(r[0], CultureInfo.InvariantCulture), Convert.ToInt64(r[1], CultureInfo.InvariantCulture), Convert.ToInt64(r[2], CultureInfo.InvariantCulture), r[3], r[4], numeric && r.Length > 5 ? r[5] : null);
    }

    private async Task RefreshAfterSchemaChangeAsync()
    {
        if (_session.Transaction.State == TransactionState.Failed)
        {
            StatusText = UiText.Get("tx.failed.refresh");
            return;
        }

        try
        {
            await RefreshSchemaAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            await _dialogs.ShowErrorAsync(UiText.Get("query.schemaRefreshFailed"), ex.Message);
        }
    }

    private void AddResult(ResultViewModel result)
    {
        if (_staged is not null)
        {
            _staged.Add(result);
            return;
        }

        Results.Add(result);
        SelectedResult = result;
    }

    private string NextTitle() => UiText.Format("results.result", (_staged?.Count ?? Results.Count) + 1);

    private static bool IsSchemaChange(string sql)
    {
        var text = sql.AsSpan().TrimStart();
        foreach (var keyword in SchemaChangingKeywords)
        {
            if (text.StartsWith(keyword, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    /// <summary>Cancels a pending diagnostics run; called when the tab closes.</summary>
    public void CancelPendingDiagnostics() => ReplaceDiagnosticsCts(null);

    private SqlRequest DiagnosticsRequest() =>
        new(_editor.Text, _editor.CaretOffset, _session.Profile.Dialect, _session.Schema);

    private static SqlDiagnostic[] ComputeDiagnostics(SqlRequest request) =>
        [.. SqlDiagnosticsProvider.GetDiagnostics(request)
            .Select(d => d with { Message = IssueText.Format(d.MessageCode, d.Args, d.Message) })];

    private CancellationToken ReplaceDiagnosticsCts(CancellationTokenSource? next)
    {
        var old = Interlocked.Exchange(ref _diagnosticsCts, next);
        old?.Cancel();
        old?.Dispose();
        return next?.Token ?? default;
    }

    /// <summary>Computes the markers at once on the calling thread (first call, schema refresh) and drops any pending run.</summary>
    private void UpdateDiagnostics()
    {
        ReplaceDiagnosticsCts(null);
        _editor.SetDiagnostics(ComputeDiagnostics(DiagnosticsRequest()));
    }

    /// <summary>Computes the markers 250 ms after the last keystroke, off the UI thread; a result older than the text is dropped.</summary>
    private void UpdateDiagnosticsDebounced()
    {
        var request = DiagnosticsRequest();
        var version = _textVersion;
        var ct = ReplaceDiagnosticsCts(new CancellationTokenSource());
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(DiagnosticsDelay, _time, ct);
                var markers = ComputeDiagnostics(request);
                _dispatcher.Post(() =>
                {
                    if (!ct.IsCancellationRequested && version == _textVersion)
                        _editor.SetDiagnostics(markers);
                });
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception)
            {
                // Diagnostics are a convenience: clear the markers rather than surface a failure.
                _dispatcher.Post(() => _editor.SetDiagnostics([]));
            }
        }, CancellationToken.None);
    }

    /// <summary>Returns the keyword case of the settings; a value older than five seconds is refreshed in the background, so a change shows up in the next popup.</summary>
    private KeywordCase CurrentKeywordCase()
    {
        if (_time.GetUtcNow() - _keywordCaseLoadedAt > TimeSpan.FromSeconds(5))
        {
            _keywordCaseLoadedAt = _time.GetUtcNow();
            _ = LoadKeywordCaseAsync();
        }

        return _keywordCase;
    }

    private async Task LoadKeywordCaseAsync()
    {
        try
        {
            _keywordCase = (await _settings.LoadAsync(CancellationToken.None)).FormatterKeywordCase;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // keeps the previous value (Upper by default)
        }
    }

    /// <summary>Completes keywords, functions and schema objects against the schema of the tab's current session.</summary>
    private sealed class SessionCompletionProvider(ConnectionSession session, Func<KeywordCase> keywordCase) : ISqlCompletionProvider
    {
        private static readonly CompositeCompletionProvider Inner =
            new(new KeywordCompletionProvider(), new SchemaCompletionProvider(), new FunctionCompletionProvider(), new SnippetCompletionProvider());

        /// <inheritdoc />
        public IReadOnlyList<CompletionItem> GetCompletions(SqlRequest request) =>
            Inner.GetCompletions(request with { Schema = session.Schema, KeywordCase = keywordCase() });
    }
}
