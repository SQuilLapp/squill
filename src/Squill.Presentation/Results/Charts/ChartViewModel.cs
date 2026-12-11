using CommunityToolkit.Mvvm.ComponentModel;

namespace Squill.Presentation.Results.Charts;

/// <summary>
/// The chart of one result tab: the settings (kept in memory only) and the <see cref="ChartData"/> computed from them off the UI thread.
/// A head sets <see cref="Settings"/>, which recomputes the chart; it calls <see cref="RefreshAsync"/> when the result changed.
/// </summary>
public sealed partial class ChartViewModel : ViewModelBase
{
    private readonly IGridDataSource _source;
    private readonly Lock _gate = new();
    private CancellationTokenSource? _cts;

    /// <summary>Initializes the view model with the guessed settings and starts computing the first chart.</summary>
    /// <param name="source">The result rows.</param>
    public ChartViewModel(IGridDataSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        _source = source;
        var guess = ChartBuilder.GuessSettings(source.Columns);
        Data = ChartData.Empty(guess.Kind);
        Settings = guess;
    }

    /// <summary>Gets or sets what to draw; setting it starts a recomputation.</summary>
    [ObservableProperty]
    public partial ChartSettings Settings { get; set; }

    /// <summary>Gets the chart of the last completed computation.</summary>
    [ObservableProperty]
    public partial ChartData Data { get; private set; }

    /// <summary>Computes the chart over the rows loaded now; a newer call cancels the one still running.</summary>
    /// <returns>A task that ends when <see cref="Data"/> holds the new chart, or when this call was superseded.</returns>
    public async Task RefreshAsync()
    {
        var cts = new CancellationTokenSource();
        CancellationTokenSource? previous;
        lock (_gate)
        {
            previous = _cts;
            _cts = cts;
        }

        await (previous?.CancelAsync() ?? Task.CompletedTask).ConfigureAwait(true);
        var settings = Settings;
        try
        {
            var data = await Task.Run(() => ChartBuilder.Build(_source, settings, cts.Token), cts.Token).ConfigureAwait(true);
            lock (_gate)
            {
                if (ReferenceEquals(_cts, cts))
                    Data = data;
            }
        }
        catch (OperationCanceledException)
        {
            // Superseded by a newer refresh.
        }
    }

    partial void OnSettingsChanged(ChartSettings value) => _ = RefreshAsync();
}
