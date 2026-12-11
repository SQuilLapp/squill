using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Squill.Core;
using Squill.Core.Design;
using Squill.Core.Transactions;
using Squill.Presentation.Localization;
using Squill.Presentation.Safety;
using Squill.Presentation.Sessions;
using Squill.Sql.Ddl;
using Squill.Sql.Refactoring;
using Squill.Sql.Transactions;

namespace Squill.Presentation.Refactoring;

/// <summary>One occurrence the rename would edit: the line before and after.</summary>
/// <param name="Line">The 1-based line number.</param>
/// <param name="Before">The line as it is.</param>
/// <param name="After">The line once renamed.</param>
public sealed record RenamePreviewEdit(int Line, string Before, string After);

/// <summary>An occurrence the rename leaves alone.</summary>
/// <param name="Line">The 1-based line number.</param>
/// <param name="Reason">Why it is skipped.</param>
public sealed record RenamePreviewSkip(int Line, string Reason);

/// <summary>What the rename does to one source: the DDL statements, or one text with its edits.</summary>
/// <param name="Source">The scope caption (<c>Database object</c>, <c>Open query tabs</c>, ...).</param>
/// <param name="Label">The text the edits belong to; empty for the DDL group.</param>
/// <param name="Statements">The DDL statements; empty for a text group.</param>
/// <param name="Edits">The edited lines.</param>
/// <param name="Skipped">The occurrences left alone.</param>
public sealed record RenamePreviewGroup(string Source, string Label, IReadOnlyList<string> Statements, IReadOnlyList<RenamePreviewEdit> Edits, IReadOnlyList<RenamePreviewSkip> Skipped);

/// <summary>A scope check box of the rename dialog.</summary>
public sealed partial class RenameScope : ObservableObject
{
    internal RenameScope(IRenameSource source) => Source = source;

    internal IRenameSource Source { get; }

    /// <summary>Gets the caption of the check box.</summary>
    public string Name => Source.Name;

    /// <summary>Gets or sets whether the source is edited.</summary>
    [ObservableProperty]
    public partial bool IsEnabled { get; set; } = true;
}

/// <summary>Renames a table or a column in the database and in the texts that mention it, after a preview of every change.</summary>
public sealed partial class RenameRefactoringViewModel : ViewModelBase
{
    private readonly ConnectionSession _session;
    private readonly IDialogService _dialogs;
    private readonly DatabaseDialect _dialect;
    private readonly SchemaSnapshot _schema;
    private IReadOnlyList<string> _statements = [];

    /// <summary>Creates the view-model for a table or column of a session.</summary>
    /// <param name="session">The session the object lives in.</param>
    /// <param name="target">The table or column to rename.</param>
    /// <param name="sources">The places that hold texts to edit.</param>
    /// <param name="dialogs">Used for the confirmations and failures.</param>
    public RenameRefactoringViewModel(ConnectionSession session, RenameTarget target, IReadOnlyList<IRenameSource> sources, IDialogService dialogs)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentNullException.ThrowIfNull(dialogs);
        _session = session;
        _dialogs = dialogs;
        _dialect = session.Profile.Dialect;
        _schema = session.Schema;
        Target = target;
        foreach (var source in sources)
            Scopes.Add(new RenameScope(source));
        NewName = target.Name;
    }

    /// <summary>Gets what is renamed.</summary>
    public RenameTarget Target { get; }

    /// <summary>Gets the scope check boxes of the texts.</summary>
    public ObservableCollection<RenameScope> Scopes { get; } = [];

    /// <summary>Gets the preview, the DDL group first.</summary>
    public ObservableCollection<RenamePreviewGroup> Preview { get; } = [];

    /// <summary>Gets or sets the new name, unquoted.</summary>
    [ObservableProperty]
    public partial string NewName { get; set; }

    /// <summary>Gets or sets whether the object itself is renamed in the database.</summary>
    [ObservableProperty]
    public partial bool RenameDatabaseObject { get; set; } = true;

    /// <summary>Gets the reason the new name is refused, empty when it is valid.</summary>
    [ObservableProperty]
    public partial string Error { get; private set; } = "";

    /// <summary>Gets the result line shown after an apply.</summary>
    [ObservableProperty]
    public partial string Summary { get; private set; } = "";

    /// <summary>Gets whether the rename was applied.</summary>
    [ObservableProperty]
    public partial bool IsApplied { get; private set; }

    /// <summary>Validates the new name and rebuilds the preview.</summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when <see cref="Preview"/> is up to date.</returns>
    public async Task RefreshPreviewAsync(CancellationToken ct = default)
    {
        Preview.Clear();
        _statements = [];
        Error = Validate();
        if (Error.Length > 0)
            return;

        if (RenameDatabaseObject)
        {
            try
            {
                _statements = BuildDdl();
                Preview.Add(new RenamePreviewGroup(UiText.Get("rename.scope.database"), "", _statements, [], []));
            }
            catch (InvalidOperationException ex)
            {
                Error = ex.Message;
                return;
            }
        }

        foreach (var scope in Scopes.Where(s => s.IsEnabled))
        {
            foreach (var doc in await scope.Source.ListAsync(ct))
            {
                var plan = Plan(doc.Text);
                if (plan.Edits.Count > 0 || plan.Skipped.Count > 0)
                    Preview.Add(Describe(scope.Name, doc.Label, doc.Text, plan));
            }
        }
    }

    /// <summary>Renames the object (first, a failure stops everything) and then edits the enabled texts.</summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the rename is done or refused.</returns>
    public async Task ApplyAsync(CancellationToken ct = default)
    {
        await RefreshPreviewAsync(ct);
        if (Error.Length > 0)
            return;

        if (_statements.Count > 0 && !await RunDdlAsync(ct))
            return;

        var edited = 0;
        var skipped = 0;
        foreach (var scope in Scopes.Where(s => s.IsEnabled))
        {
            foreach (var doc in await scope.Source.ListAsync(ct))
            {
                var plan = Plan(doc.Text);
                skipped += plan.Skipped.Count;
                if (plan.Edits.Count == 0)
                    continue;
                await doc.SaveAsync(plan.ApplyTo(doc.Text), ct);
                edited++;
            }
        }

        Summary = UiText.Format("rename.summary", _statements.Count, edited, skipped);
        IsApplied = true;
    }

    private RenamePlan Plan(string text) => RenamePlanner.Plan(text, _dialect, Target, NewName.Trim(), _schema);

    private string Validate()
    {
        var name = NewName.Trim();
        if (name.Length == 0)
            return UiText.Get("rename.error.empty");
        if (name == Target.Name)
            return UiText.Get("rename.error.same");
        var exists = Target.Kind == RenameTargetKind.Table
            ? _schema.Tables.Any(t => SameSchema(t) && string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase))
            : FindTable()?.Columns.Any(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase)) == true;
        return exists ? UiText.Format("rename.error.exists", name) : "";
    }

    private bool SameSchema(TableInfo t) => Target.Schema is null || Target.Schema == t.Schema;

    private TableInfo? FindTable()
    {
        var name = Target.Kind == RenameTargetKind.Table ? Target.Name : Target.Table;
        return _schema.Tables.FirstOrDefault(t => SameSchema(t) && t.Name == name);
    }

    private IReadOnlyList<string> BuildDdl()
    {
        var table = FindTable();
        if (table is null || table.Kind != TableKind.Table || !DdlGenerators.CanDesign(_dialect))
            throw new InvalidOperationException(UiText.Get("rename.error.noDdl"));

        var name = NewName.Trim();
        var original = TableDesign.FromTable(table, _schema.Triggers);
        string Map(string c) => Target.Kind == RenameTargetKind.Column && c == Target.Name ? name : c;
        var edited = Target.Kind == RenameTargetKind.Table
            ? original with { Name = name }
            : original with
            {
                Columns = [.. original.Columns.Select(c => c.Name == Target.Name ? c with { Name = name } : c)],
                PrimaryKey = [.. original.PrimaryKey.Select(Map)],
                Indexes = [.. original.Indexes.Select(i => i with { Columns = [.. i.Columns.Select(Map)] })],
                ForeignKeys = [.. original.ForeignKeys.Select(f => f with { Columns = [.. f.Columns.Select(Map)] })],
            };
        return DdlGenerators.For(_dialect).Alter(original, edited);
    }

    private static RenamePreviewGroup Describe(string source, string label, string text, RenamePlan plan)
    {
        var before = text.Split('\n');
        var after = plan.ApplyTo(text).Split('\n');
        List<RenamePreviewEdit> edits = [];
        for (var i = 0; i < before.Length; i++)
        {
            if (before[i] != after[i])
                edits.Add(new RenamePreviewEdit(i + 1, before[i].TrimEnd('\r'), after[i].TrimEnd('\r')));
        }

        var skipped = plan.Skipped.Select(s => new RenamePreviewSkip(text.AsSpan(0, s.Range.Start).Count('\n') + 1, s.Reason)).ToList();
        return new RenamePreviewGroup(source, label, [], edits, skipped);
    }

    private async Task<bool> RunDdlAsync(CancellationToken ct)
    {
        if (ReadOnlyEngine.Reason(_dialect) is { } readOnly)
        {
            Error = readOnly;
            return false;
        }

        var tx = _session.Transaction;
        var transactional = DdlGenerators.UsesTransactionalDdl(_dialect);
        if (!transactional && tx.State == TransactionState.Open
            && !await _dialogs.ConfirmAsync(UiText.Get("tx.implicitCommit.title"), UiText.Get("tx.implicitCommit.message")))
            return false;
        var tableName = Target.Kind == RenameTargetKind.Table ? Target.Name : Target.Table!;
        if (!await ProductionRequestBuilder.ConfirmWriteAsync(_dialogs, _session.Profile, ConfirmationKind.SchemaChange, _statements, _statements.Count, tableName, tx.Mode))
            return false;

        using var operation = tx.BeginOperation();
        var title = UiText.Format("rename.title", Target.Name);
        var lead = 0;
        var tail = _statements.Count;
        if (transactional)
        {
            while (lead < tail && IsPragma(_statements[lead]))
                lead++;
            while (tail > lead && IsPragma(_statements[tail - 1]))
                tail--;
        }

        StatementScope? scope = null;
        try
        {
            for (var i = 0; i < _statements.Count; i++)
            {
                if (transactional && i == lead && lead < tail)
                    scope = await SqlRunner.BeginScopeAsync(_session.Connection, _dialect, tx, title, ct);
                if (transactional && i == tail && scope is not null)
                {
                    await scope.CompleteAsync(ct);
                    scope = null;
                }

                var sql = _statements[i];
                var rows = await SqlRunner.ExecuteAsync(_session.Connection, sql, [], ct);
                if (scope is not null)
                    scope.Observe(sql, rows);
                else if (!IsPragma(sql))
                    tx.ObserveSuccess(sql, StatementClassifier.Classify(sql, _dialect), rows, title);
            }

            if (scope is not null)
                await scope.CompleteAsync(ct);
            await _session.RefreshSchemaAsync(ct);
            return true;
        }
        catch (Exception ex)
        {
            if (scope is not null)
                await scope.FailAsync();
            if (transactional)
            {
                // Restores what a SQLite rebuild switched off; the violation check is skipped on purpose.
                foreach (var pragma in _statements.Skip(tail).Where(s => !s.Contains("foreign_key_check", StringComparison.OrdinalIgnoreCase)))
                {
                    try
                    {
                        await SqlRunner.ExecuteAsync(_session.Connection, pragma, [], CancellationToken.None);
                    }
                    catch (Exception)
                    {
                        // Best effort: the original failure is reported instead.
                    }
                }
            }

            await _dialogs.ShowErrorAsync(UiText.Get("rename.failed"), ex.Message);
            return false;
        }
    }

    private static bool IsPragma(string sql) => sql.AsSpan().TrimStart().StartsWith("PRAGMA", StringComparison.OrdinalIgnoreCase);
}
