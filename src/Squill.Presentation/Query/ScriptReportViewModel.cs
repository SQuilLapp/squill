namespace Squill.Presentation.Query;

/// <summary>How a statement of a script ended.</summary>
public enum ScriptStatementStatus
{
    /// <summary>The statement ran.</summary>
    Ok,

    /// <summary>The statement raised an error.</summary>
    Failed,

    /// <summary>The statement did not run: an earlier failure stopped the script or the transaction is failed.</summary>
    Skipped,

    /// <summary>The run was cancelled while the statement was executing.</summary>
    Cancelled,
}

/// <summary>One statement line of a <see cref="ScriptReportViewModel"/>.</summary>
/// <param name="Index">One-based position of the statement in the script.</param>
/// <param name="Line">One-based line of the statement start in the editor.</param>
/// <param name="Text">First line of the statement.</param>
/// <param name="Status">How the statement ended.</param>
/// <param name="Rows">Rows returned or affected, <see langword="null"/> when unknown or not run.</param>
/// <param name="Duration">Execution time.</param>
/// <param name="Error">The error message, empty unless the statement failed or was skipped by a failed transaction.</param>
/// <param name="Span">The statement in the editor text, to select it.</param>
/// <param name="Results">The grids and messages the statement produced and kept.</param>
public sealed record ScriptReportRow(
    int Index, int Line, string Text, ScriptStatementStatus Status, long? Rows, TimeSpan Duration, string Error, Squill.Core.TextRange Span, IReadOnlyList<ResultViewModel> Results);

/// <summary>The summary result of a script run: one row per statement.</summary>
public sealed class ScriptReportViewModel
{
    private readonly Action<ScriptReportRow> _select;

    internal ScriptReportViewModel(IReadOnlyList<ScriptReportRow> rows, bool gridsDropped, Action<ScriptReportRow> select)
    {
        Rows = rows;
        GridsDropped = gridsDropped;
        _select = select;
    }

    /// <summary>Gets the statements in script order.</summary>
    public IReadOnlyList<ScriptReportRow> Rows { get; }

    /// <summary>Gets whether grids beyond <see cref="MaxKeptGrids"/> were not kept, only their row counts.</summary>
    public bool GridsDropped { get; }

    /// <summary>The number of grid results of a script that are kept.</summary>
    public const int MaxKeptGrids = 20;

    /// <summary>Gets the number of statements with <see cref="ScriptStatementStatus.Failed"/>.</summary>
    public int FailedCount => Rows.Count(r => r.Status == ScriptStatementStatus.Failed);

    /// <summary>Selects the statement of a row in the editor and shows its own result, if any.</summary>
    /// <param name="row">A row of <see cref="Rows"/>.</param>
    public void SelectRow(ScriptReportRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        _select(row);
    }
}
