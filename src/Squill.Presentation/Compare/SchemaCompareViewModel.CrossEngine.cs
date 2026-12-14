using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Squill.Core;
using Squill.Core.Schema.CrossEngine;
using Squill.Presentation.Localization;
using Squill.Sql.Migration;

namespace Squill.Presentation.Compare;

/// <summary>One column of the source whose PostgreSQL mapping is approximate, listed in the mapping review before a cross-engine comparison.</summary>
public sealed partial class MappingReviewRowViewModel : ViewModelBase
{
    private readonly Action _changed;

    internal MappingReviewRowViewModel(string table, string column, string sourceType, string proposedType, string lossText, Action changed)
    {
        Table = table;
        Column = column;
        SourceType = sourceType;
        ProposedType = proposedType;
        LossText = lossText;
        _changed = changed;
    }

    /// <summary>Gets the PostgreSQL types a lossy mapping can be replaced by.</summary>
    public static IReadOnlyList<string> OverrideChoices { get; } =
        ["text", "varchar(255)", "bigint", "numeric(18,6)", "double precision", "boolean", "date", "time", "timestamp", "uuid", "jsonb", "bytea"];

    /// <summary>Gets the source table.</summary>
    public string Table { get; }

    /// <summary>Gets the source column.</summary>
    public string Column { get; }

    /// <summary>Gets the declared source type.</summary>
    public string SourceType { get; }

    /// <summary>Gets the PostgreSQL type the mapping proposes.</summary>
    public string ProposedType { get; }

    /// <summary>Gets the localized sentence saying what is approximate.</summary>
    public string LossText { get; }

    /// <summary>Gets or sets whether the user accepts the proposed type.</summary>
    [ObservableProperty]
    public partial bool Accept { get; set; }

    /// <summary>Gets or sets the PostgreSQL type chosen instead of the proposal (one of <see cref="OverrideChoices"/>), <see langword="null"/> for none.</summary>
    [ObservableProperty]
    public partial string? OverrideType { get; set; }

    /// <summary>Gets whether the row no longer blocks the comparison: accepted or overridden.</summary>
    public bool IsResolved => Accept || OverrideType is not null;

    internal string Key => $"{Table}.{Column}|{SourceType}".ToLowerInvariant();

    partial void OnAcceptChanged(bool value) => Changed();

    partial void OnOverrideTypeChanged(string? value) => Changed();

    private void Changed()
    {
        OnPropertyChanged(nameof(IsResolved));
        _changed();
    }
}

/// <summary>One row of the result list of a cross-engine comparison; <see cref="IsMuted"/> rows are equal or equivalent and need no action.</summary>
public sealed class CrossEngineRowViewModel
{
    internal CrossEngineRowViewModel(CrossEngineItem item) => Item = item;

    /// <summary>Gets the compared object.</summary>
    public CrossEngineItem Item { get; }

    /// <summary>Gets the table, followed by the column, key or index when there is one.</summary>
    public string Name => Item.Subject.Length == 0 ? Item.Table : $"{Item.Table}.{Item.Subject}";

    /// <summary>Gets the localized upper-case verdict.</summary>
    public string VerdictText => UiText.Get(Item.Verdict switch
    {
        CrossEngineVerdict.Equal => "compare.verdict.equal",
        CrossEngineVerdict.EquivalentUnderMapping => "compare.verdict.equivalent",
        CrossEngineVerdict.Different => "compare.verdict.different",
        CrossEngineVerdict.OnlyInSource => "compare.verdict.onlySource",
        _ => "compare.verdict.onlyTarget",
    });

    /// <summary>Gets the mapping used or the reason of the difference; empty when there is none.</summary>
    public string Detail => Item.Mapping ?? Item.Reason ?? "";

    /// <summary>Gets whether the row is shown muted: nothing to do for an equal or equivalent object.</summary>
    public bool IsMuted => Item.Verdict is CrossEngineVerdict.Equal or CrossEngineVerdict.EquivalentUnderMapping;
}

public sealed partial class SchemaCompareViewModel
{
    private readonly Dictionary<string, (bool Accept, string? Override)> _decisions = [];
    private SchemaSnapshot? _readSource;
    private SchemaSnapshot? _readTarget;
    private CrossEngineComparison? _crossComparison;

    /// <summary>Gets the columns whose mapping must be accepted or overridden before the comparison; filled in <see cref="CompareState.Reviewing"/>.</summary>
    public ObservableCollection<MappingReviewRowViewModel> Review { get; } = [];

    /// <summary>Gets the rows of the cross-engine result, empty for a same-engine comparison.</summary>
    public ObservableCollection<CrossEngineRowViewModel> CrossRows { get; } = [];

    /// <summary>Gets whether the current source and target are the supported cross-engine pair (SQLite or MySQL to PostgreSQL).</summary>
    public bool IsCrossEngine => IsPair(Source, Target);

    /// <summary>Gets the localized refusal when source and target are of different engines and not the supported pair, empty otherwise.</summary>
    public string PairMessage => Source is { } s && Target is { } t && s.Dialect != t.Dialect && !IsPair(s, t) ? UiText.Get("compare.pair.unsupported") : "";

    private static bool IsPair(CompareEndpoint? source, CompareEndpoint? target) =>
        source is not null && target is not null && CrossEnginePair.For(source.Dialect, target.Dialect) is not null;

    private CrossEnginePair Pair() => CrossEnginePair.For(_comparedSource!.Dialect, _comparedTarget!.Dialect)!;

    private void RaisePair()
    {
        OnPropertyChanged(nameof(IsCrossEngine));
        OnPropertyChanged(nameof(PairMessage));
        CompareCommand.NotifyCanExecuteChanged();
    }

    private void OnReviewChanged()
    {
        foreach (var r in Review)
            _decisions[r.Key] = (r.Accept, r.OverrideType);
        CompareCommand.NotifyCanExecuteChanged();
    }

    private bool ReviewResolved() => Review.All(r => r.IsResolved);

    private void ClearCross()
    {
        _crossComparison = null;
        _readSource = _readTarget = null;
        Review.Clear();
        CrossRows.Clear();
    }

    // Lists the lossy columns of the source; the user's earlier decisions on the same column and type are kept across comparisons.
    private void BuildReview(SchemaSnapshot source)
    {
        var pair = Pair();
        Review.Clear();
        foreach (var table in source.Tables.Where(t => t.Kind == TableKind.Table))
        {
            var singlePk = table.Columns.Count(c => c.IsPrimaryKey) == 1;
            foreach (var column in table.Columns)
            {
                var (neutral, l1) = pair.Source.ToNeutral(column.DataType, singlePk && column.IsPrimaryKey);
                var (text, l2) = pair.Target.FromNeutral(neutral with { IsAutoIncrement = false });
                if ((l1 ?? l2) is not { } loss)
                    continue;
                var row = new MappingReviewRowViewModel(table.Name, column.Name, column.DataType, text,
                    IssueText.Format(loss.Code, [loss.TypeText], loss.Kind.ToString()), OnReviewChanged);
                if (_decisions.TryGetValue(row.Key, out var d))
                {
                    row.Accept = d.Accept;
                    row.OverrideType = d.Override;
                }

                Review.Add(row);
            }
        }
    }

    // An override is applied as the SQLite declared type that maps back exactly to it, so that the comparer and the script builder need no special case.
    // shortcut: integer widths are not overridable (SQLite integers are 64 bits), upgrade with a per-column override in the builder.
    private SchemaSnapshot WithOverrides(SchemaSnapshot source)
    {
        var pair = Pair();
        var overrides = Review.Where(r => r.OverrideType is not null).ToDictionary(r => r.Key, r => r.OverrideType!);
        if (overrides.Count == 0)
            return source;
        return source with
        {
            Tables =
            [
                .. source.Tables.Select(t => t with
                {
                    Columns = [.. t.Columns.Select(c => overrides.TryGetValue($"{t.Name}.{c.Name}|{c.DataType}".ToLowerInvariant(), out var type)
                        ? c with { DataType = pair.Source.FromNeutral(pair.Target.ToNeutral(type).Type).TypeText }
                        : c)],
                }),
            ],
        };
    }

    // Reads done: either stop at the mapping review or go on to the comparison.
    private void ContinueCross(SchemaSnapshot source, SchemaSnapshot target, TimeSpan duration)
    {
        _readSource = source;
        _readTarget = target;
        BuildReview(source);
        if (Review.Count > 0 && !ReviewResolved())
        {
            Groups.Clear();
            _items.Clear();
            CrossRows.Clear();
            State = CompareState.Reviewing;
            RaiseSummary();
            return;
        }

        ShowCross(duration);
    }

    private void ShowCross(TimeSpan duration)
    {
        var effective = WithOverrides(_readSource!);
        var comparison = CrossEngineComparer.Compare(effective, _readTarget!, new CrossEngineNames(), Pair());
        _sourceSnapshot = effective;
        _targetSnapshot = _readTarget;
        _comparison = null;
        _crossComparison = comparison;
        _items.Clear();
        Groups.Clear();
        SelectedItem = null;
        CrossRows.Clear();
        foreach (var item in comparison.Items)
            CrossRows.Add(new CrossEngineRowViewModel(item));
        ComparedAt = _time.GetUtcNow();
        Duration = duration;
        ExecuteError = "";
        State = CompareState.Ready;
        BuildScript(immediate: true, replaceEdits: true);
        OnPropertyChanged(nameof(ComparedText));
        RaiseSummary();
    }
}
