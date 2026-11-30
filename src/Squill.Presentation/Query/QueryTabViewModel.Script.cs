using System.Diagnostics;
using Squill.Core;
using Squill.Platform.Settings;
using Squill.Presentation.Localization;
using Squill.Sql.Analysis;

namespace Squill.Presentation.Query;

public sealed partial class QueryTabViewModel
{
    /// <summary>Runs the statements of a whole script following the error policy and adds the report result.</summary>
    /// <returns>The number of statements that ran without error.</returns>
    private async Task<int> RunScriptAsync(IReadOnlyList<string> statements, IReadOnlyList<TextRange> spans, int maxRows, Dictionary<string, ParameterValue> values, CancellationToken ct)
    {
        var policy = ScriptPolicy ?? (await _settings.LoadAsync(ct)).ScriptErrorPolicy;
        var dialect = _session.Profile.Dialect;
        var text = _editor.Text;
        List<ScriptReportRow> rows = [];
        List<SqlDiagnostic> errors = [];
        var completed = 0;
        var stop = false;
        var cancelled = false;
        _scriptGrids = 0;
        _scriptGridsDropped = false;
        try
        {
            for (var i = 0; i < spans.Count; i++)
            {
                var span = spans[i];
                var original = text.Substring(span.Start, span.Length);
                var first = original.TrimStart().Split('\n', 2)[0].TrimEnd();
                var line = text.AsSpan(0, span.Start).Count('\n') + 1;
                if (stop)
                {
                    rows.Add(new ScriptReportRow(i + 1, line, first, cancelled ? ScriptStatementStatus.Cancelled : ScriptStatementStatus.Skipped, null, TimeSpan.Zero, "", span, []));
                    continue;
                }

                var before = Results.Count;
                var clock = Stopwatch.StartNew();
                bool ok;
                try
                {
                    ok = await RunStatementAsync(statements[i], maxRows, values, RunMode.Run, ct);
                }
                catch (OperationCanceledException)
                {
                    rows.Add(new ScriptReportRow(i + 1, line, first, ScriptStatementStatus.Cancelled, null, clock.Elapsed, "", span, [.. Results.Skip(before)]));
                    cancelled = stop = true;
                    continue;
                }

                var produced = Results.Skip(before).ToList();
                if (ok)
                {
                    completed++;
                    rows.Add(new ScriptReportRow(i + 1, line, first, ScriptStatementStatus.Ok, _stmtRows, clock.Elapsed, "", span, produced));
                    continue;
                }

                var status = _stmtSkipped ? ScriptStatementStatus.Skipped : ScriptStatementStatus.Failed;
                rows.Add(new ScriptReportRow(i + 1, line, first, status, null, clock.Elapsed, _stmtError, span, produced));
                if (status == ScriptStatementStatus.Failed)
                    errors.Add(ErrorDiagnostic(dialect, span, statements[i], text, _stmtError));
                if (policy == ScriptRunPolicy.Ask && status == ScriptStatementStatus.Failed)
                {
                    var choice = await _dialogs.AskScriptErrorAsync(first, _stmtError);
                    if (choice == ScriptErrorChoice.ContinueAlways)
                        policy = ScriptRunPolicy.Continue;
                    else if (choice == ScriptErrorChoice.Stop)
                        stop = true;
                }
                else if (policy == ScriptRunPolicy.Stop)
                {
                    stop = true;
                }
            }
        }
        finally
        {
            _scriptGrids = -1;
        }

        var report = new ScriptReportViewModel(rows, _scriptGridsDropped, SelectScriptRow);
        AddResult(ResultViewModel.ForScript(UiText.Get("results.script"), report, _dialogs));
        if (errors.Count > 0)
        {
            ReplaceDiagnosticsCts(null);
            _editor.SetDiagnostics([.. ComputeDiagnostics(DiagnosticsRequest()), .. errors]);
        }

        ct.ThrowIfCancellationRequested();
        if (cancelled)
            throw new OperationCanceledException(ct);
        return completed;
    }

    private ScriptRunPolicy _defaultScriptPolicy;

    /// <summary>Gets the policy the next script run follows: the one chosen for this tab, otherwise the saved default as last loaded by <see cref="LoadScriptPolicyAsync"/>.</summary>
    public ScriptRunPolicy EffectiveScriptPolicy => ScriptPolicy ?? _defaultScriptPolicy;

    /// <summary>Reads the saved default policy so <see cref="EffectiveScriptPolicy"/> shows it.</summary>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>A task that completes when the default is loaded.</returns>
    public async Task LoadScriptPolicyAsync(CancellationToken ct = default) => _defaultScriptPolicy = (await _settings.LoadAsync(ct)).ScriptErrorPolicy;

    /// <summary>Chooses what running a whole script does when a statement fails, for this tab only.</summary>
    /// <param name="policy">The policy.</param>
    [CommunityToolkit.Mvvm.Input.RelayCommand]
    private void SetScriptPolicy(ScriptRunPolicy policy) => ScriptPolicy = policy;

    private static SqlDiagnostic ErrorDiagnostic(DatabaseDialect dialect, TextRange span, string statement, string text, string message)
    {
        var offset = Math.Min(ErrorPositionParser.Parse(dialect, statement, message), span.Length);
        var start = span.Start + offset;
        var length = 0;
        while (start + length < span.End && char.IsLetterOrDigit(text[start + length]))
            length++;
        return new SqlDiagnostic(new TextRange(start, Math.Max(1, Math.Min(length, text.Length - start))), DiagnosticSeverity.Error, message, "SQL2001");
    }

    private void SelectScriptRow(ScriptReportRow row)
    {
        _editor.Selection = row.Span;
        if (row.Results.Count > 0 && Results.Contains(row.Results[0]))
            SelectedResult = row.Results[0];
    }
}
