using CommunityToolkit.Mvvm.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.Input;
using Squill.Core;
using Squill.Presentation.Localization;

namespace Squill.Presentation.Results;

/// <summary>One row of the value list of the column menu.</summary>
/// <param name="value">The typed value, <see langword="null"/> for the NULL row.</param>
/// <param name="text">The formatted value as shown in the list.</param>
/// <param name="count">How many loaded rows hold the value.</param>
public sealed partial class ValueItem(object? value, string text, int count) : ObservableObject
{
    /// <summary>Gets the typed value, <see langword="null"/> for the NULL row.</summary>
    public object? Value { get; } = value;

    /// <summary>Gets the formatted value as shown in the list.</summary>
    public string Text { get; } = text;

    /// <summary>Gets how many loaded rows hold the value.</summary>
    public int Count { get; } = count;

    /// <summary>Gets or sets whether the value is kept by the filter.</summary>
    [ObservableProperty]
    public partial bool IsChecked { get; set; }
}

/// <summary>One label / value line of the statistics section.</summary>
/// <param name="Label">The localized name of the statistic.</param>
/// <param name="Value">The formatted value.</param>
public sealed record StatisticRow(string Label, string Value);

/// <summary>The aggregates the database computed over the whole source table for one column.</summary>
/// <param name="Rows">The number of rows of the table.</param>
/// <param name="NonNull">How many rows hold a value.</param>
/// <param name="Distinct">The number of distinct values.</param>
/// <param name="Min">The smallest value, or <see langword="null"/>.</param>
/// <param name="Max">The largest value, or <see langword="null"/>.</param>
/// <param name="Avg">The average of a numeric column, else <see langword="null"/>.</param>
public sealed record ServerStatistics(long Rows, long NonNull, long Distinct, object? Min, object? Max, object? Avg);

/// <summary>The column menu of the grid header: sort, filter by value, clear, copy name. Dispose it when the menu closes.</summary>
public sealed partial class ColumnMenuViewModel : ViewModelBase, IDisposable
{
    private const int ValueCap = 500;
    private readonly ResultViewState _state;
    private readonly ColumnInfo _info;
    private readonly CancellationTokenSource _cts = new();
    private List<ValueItem> _all = [];
    private IReadOnlyList<ValueItem> _values = [];
    private string _valueSearch = "";
    private readonly IGridDataSource _grid;
    private readonly IUiDispatcher _dispatcher;
    private Task<ColumnStatistics?>? _statisticsTask;
    private readonly Func<CancellationToken, Task<ServerStatistics?>>? _server;

    internal ColumnMenuViewModel(ResultViewState state, IGridDataSource grid, int column, IUiDispatcher dispatcher, Func<CancellationToken, Task<ServerStatistics?>>? server = null)
    {
        _server = server;
        _state = state;
        _grid = grid;
        _dispatcher = dispatcher;
        Column = column;
        _info = grid.Columns[column];
        IsLoadingValues = true;
        ValuesLoaded = LoadAsync(grid, dispatcher);
    }

    /// <summary>Gets the ordinal of the column.</summary>
    public int Column { get; }

    /// <summary>Gets the column name, for the head to copy to the clipboard (no clipboard service is reachable from Presentation).</summary>
    public string ColumnName => _info.Name;

    /// <summary>Gets whether a sort may be switched on (false while the result has pending changes).</summary>
    public bool CanSort => _state.CanChange;

    /// <summary>Gets why the menu cannot change the view, or <see langword="null"/>.</summary>
    public string? BlockedReason => _state.BlockedReason;

    /// <summary>Gets the sort applied to this column, or <see langword="null"/>.</summary>
    public GridSort? CurrentSort => _state.Sort is { } s && s.Column == Column ? s : null;

    /// <summary>Gets whether the value list is still being computed.</summary>
    [ObservableProperty]
    public partial bool IsLoadingValues { get; private set; }

    /// <summary>Gets whether the column holds more distinct values than the list shows.</summary>
    [ObservableProperty]
    public partial bool ValuesTruncated { get; private set; }

    /// <summary>Gets the hint under a truncated list, or <see langword="null"/>.</summary>
    public string? ValuesHint => ValuesTruncated ? UiText.Format("results.columnMenu.valuesTruncated", ValueCap) : null;

    /// <summary>Gets the statistics of the column, or <see langword="null"/> until <see cref="LoadStatisticsAsync"/> has completed.</summary>
    [ObservableProperty]
    public partial ColumnStatistics? Statistics { get; private set; }

    /// <summary>Gets the header of the statistics section; it says the numbers cover the loaded rows only.</summary>
    public string StatisticsHeader => UiText.Format("results.columnMenu.statisticsHeader", _grid.RowCount);

    /// <summary>Computes <see cref="Statistics"/> off the UI thread the first time it is called (when the user opens the Statistics section).</summary>
    /// <returns>A task that completes with the statistics, or <see langword="null"/> when the menu was disposed meanwhile.</returns>
    public Task<ColumnStatistics?> LoadStatisticsAsync() => _statisticsTask ??= ComputeStatisticsAsync();

    /// <summary>Gets the lines of the statistics section (empty until <see cref="Statistics"/> is computed).</summary>
    public IReadOnlyList<StatisticRow> StatisticsRows => Statistics is { } s ? BuildRows(s) : [];

    /// <summary>Gets the 20 histogram bucket counts of the column, empty for a text column or before <see cref="Statistics"/> is computed.</summary>
    public IReadOnlyList<int> HistogramCounts => Statistics is { } s ? [.. s.Histogram.Select(b => b.Count)] : [];

    /// <summary>Gets whether the source table of the column is known, so that <see cref="ComputeOnServerCommand"/> can run.</summary>
    public bool CanComputeOnServer => _server is not null;

    /// <summary>Gets the lines computed by the database over the whole table (empty until <see cref="ComputeOnServerCommand"/> has run).</summary>
    [ObservableProperty]
    public partial IReadOnlyList<StatisticRow> ServerRows { get; private set; } = [];

    /// <summary>Gets the error of the last server computation, or <see langword="null"/>.</summary>
    [ObservableProperty]
    public partial string? ServerError { get; private set; }

    /// <summary>Gets whether a server computation is running.</summary>
    [ObservableProperty]
    public partial bool IsComputingOnServer { get; private set; }

    /// <summary>Gets a task that completes when the value list is ready.</summary>
    public Task ValuesLoaded { get; }

    /// <summary>Gets or sets the text that narrows <see cref="Values"/> (case-insensitive); a non-empty text also unchecks every value it hides.</summary>
    public string ValueSearch
    {
        get => _valueSearch;
        set
        {
            value ??= "";
            if (!SetProperty(ref _valueSearch, value))
                return;
            var shown = Narrow(_all);
            // Searching selects: only the values that come up stay checked.
            if (value.Length > 0)
            {
                var kept = shown.ToHashSet();
                foreach (var item in _all)
                    item.IsChecked = kept.Contains(item);
            }

            Values = shown;
        }
    }

    /// <summary>Gets the value rows matching <see cref="ValueSearch"/>.</summary>
    public IReadOnlyList<ValueItem> Values
    {
        get => _values;
        private set => SetProperty(ref _values, value);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _cts.Cancel();
        _cts.Dispose();
    }

    // One read-only aggregate query on the source table, through the session of the result.
    [RelayCommand]
    private async Task ComputeOnServerAsync()
    {
        if (_server is null || IsComputingOnServer)
            return;
        IsComputingOnServer = true;
        ServerError = null;
        try
        {
            var r = await _server(_cts.Token);
            if (_cts.IsCancellationRequested)
                return;
            ServerRows = r is null ? [] : BuildServerRows(r);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            ServerError = ex.Message;
        }
        finally
        {
            IsComputingOnServer = false;
        }
    }

    [RelayCommand]
    private void SortAscending() => _state.SetSort(new GridSort(Column, false));

    [RelayCommand]
    private void SortDescending() => _state.SetSort(new GridSort(Column, true));

    // All values checked means "no value filter"; a set with nothing checked matches no row.
    [RelayCommand]
    private void ApplyValues()
    {
        if (!_state.CanChange || IsLoadingValues)
            return;
        var kept = _all.Where(v => v.IsChecked).Select(v => v.Value).ToList();
        RemoveFilters(valueFiltersOnly: true);
        if (kept.Count != _all.Count)
            _state.AddFilter(GridFilterMatcher.CreateIn(_info, kept));
    }

    [RelayCommand]
    private void ClearColumnFilter()
    {
        RemoveFilters(valueFiltersOnly: false);
        foreach (var item in _all)
            item.IsChecked = true;
    }

    private void RemoveFilters(bool valueFiltersOnly)
    {
        foreach (var chip in _state.Filters
            .Where(c => c.Filter.Column == Column && (!valueFiltersOnly || c.Filter.Operator is GridFilterOperator.In or GridFilterOperator.Equals))
            .ToList())
            _state.RemoveFilter(chip);
    }

    private List<ValueItem> Narrow(List<ValueItem> all) =>
        _valueSearch.Length == 0 ? all : [.. all.Where(v => v.Text.Contains(_valueSearch, StringComparison.OrdinalIgnoreCase))];

    private string Fmt(object? value) => value is null ? "NULL" : CellFormatter.Format(value, _info) ?? "NULL";

    private static string Num(double value) => value.ToString("G6", CultureInfo.CurrentCulture);

    private List<StatisticRow> BuildRows(ColumnStatistics s)
    {
        List<StatisticRow> rows =
        [
            new(UiText.Get("results.stats.rows"), s.Rows.ToString("N0", CultureInfo.CurrentCulture)),
            new(UiText.Get("results.stats.nulls"), $"{s.Nulls.ToString("N0", CultureInfo.CurrentCulture)} ({s.NullPercent.ToString("0.#", CultureInfo.CurrentCulture)} %)"),
            new(UiText.Get("results.stats.distinct"), s.Distinct.ToString("N0", CultureInfo.CurrentCulture)),
        ];
        if (s.Min is not null)
            rows.Add(new(UiText.Get("results.stats.min"), Fmt(s.Min)));
        if (s.Max is not null)
            rows.Add(new(UiText.Get("results.stats.max"), Fmt(s.Max)));
        if (s.Mean is { } mean)
            rows.Add(new(UiText.Get("results.stats.mean"), Num(mean)));
        if (s.Median is { } median)
            rows.Add(new(UiText.Get("results.stats.median"), Num(median)));
        if (s.StdDev is { } sd)
            rows.Add(new(UiText.Get("results.stats.stdDev"), Num(sd)));
        if (s.MinLength is { } lo && s.MaxLength is { } hi && s.AvgLength is { } avg)
            rows.Add(new(UiText.Get("results.stats.length"), $"{lo} / {Num(avg)} / {hi}"));
        return rows;
    }

    private List<StatisticRow> BuildServerRows(ServerStatistics r)
    {
        List<StatisticRow> rows =
        [
            new(UiText.Get("results.stats.rows"), r.Rows.ToString("N0", CultureInfo.CurrentCulture)),
            new(UiText.Get("results.stats.nulls"), (r.Rows - r.NonNull).ToString("N0", CultureInfo.CurrentCulture)),
            new(UiText.Get("results.stats.distinct"), r.Distinct.ToString("N0", CultureInfo.CurrentCulture)),
            new(UiText.Get("results.stats.min"), Fmt(r.Min)),
            new(UiText.Get("results.stats.max"), Fmt(r.Max)),
        ];
        if (r.Avg is not null)
            rows.Add(new(UiText.Get("results.stats.mean"), Fmt(r.Avg)));
        return rows;
    }

    private async Task<ColumnStatistics?> ComputeStatisticsAsync()
    {
        var ct = _cts.Token;
        try
        {
            var stats = await Task.Run(() => ColumnStatistics.Compute(_grid, Column, ct), ct).ConfigureAwait(false);
            _dispatcher.Post(() =>
            {
                if (ct.IsCancellationRequested)
                    return;
                Statistics = stats;
                OnPropertyChanged(nameof(StatisticsRows));
                OnPropertyChanged(nameof(HistogramCounts));
            });
            return stats;
        }
        catch (OperationCanceledException)
        {
            return null;
        }
    }

    private async Task LoadAsync(IGridDataSource grid, IUiDispatcher dispatcher)
    {
        var ct = _cts.Token;
        var existing = _state.Filters.Select(c => c.Filter)
            .FirstOrDefault(f => f.Column == Column && f.Operator is GridFilterOperator.In or GridFilterOperator.Equals);
        var done = new TaskCompletionSource();
        try
        {
            var (counts, truncated) = await Task.Run(() => ColumnValueCounts.Compute(grid, Column, ValueCap, ct), ct).ConfigureAwait(false);
            dispatcher.Post(() =>
            {
                try
                {
                    if (ct.IsCancellationRequested)
                        return;
                    _all = [.. counts.Select(c => new ValueItem(c.Value, c.Value is null ? "NULL" : CellFormatter.Format(c.Value, _info) ?? "NULL", c.Count)
                    {
                        IsChecked = existing is null || GridFilterMatcher.Matches(existing, _info, c.Value),
                    })];
                    Values = Narrow(_all);
                    ValuesTruncated = truncated;
                    OnPropertyChanged(nameof(ValuesHint));
                    IsLoadingValues = false;
                }
                finally
                {
                    done.SetResult();
                }
            });
            await done.Task.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }
    }
}
