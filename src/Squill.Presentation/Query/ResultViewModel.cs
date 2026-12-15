using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Squill.Core;
using Squill.Presentation.Editing;
using Squill.Presentation.Localization;
using Squill.Presentation.Results;

namespace Squill.Presentation.Query;

/// <summary>One result of a run: either a grid of rows or a message.</summary>
public sealed partial class ResultViewModel : ViewModelBase
{
    private readonly IDialogService _dialogs;

    private string? _baseReason;

    private ResultViewModel(ResultKind kind, string title, StreamingGridDataSource? grid, string text, IDialogService dialogs, IUiDispatcher? dispatcher = null)
    {
        _dialogs = dialogs;
        Kind = kind;
        Title = title;
        Grid = grid;
        Text = text;
        Header = title;
        if (grid is not null)
        {
            _baseReason = ReadOnlyReason = "loading";
            View = new ResultViewState(this, dispatcher ?? InlineDispatcher.Instance);
            grid.Changed += (_, _) => UpdateHeader();
            Selection = new GridSelection();
            Preview = new CellPreviewViewModel(this);
        }
    }

    /// <summary>Gets the filters, search and sort of a grid result, or <see langword="null"/> for a message.</summary>
    public ResultViewState? View { get; }

    internal IDialogService Dialogs => _dialogs;

    /// <summary>Gets the preview of the selected cell's full value, or <see langword="null"/> for a message.</summary>
    public CellPreviewViewModel? Preview { get; }

    /// <summary>Gets the tab header: the title, then the loaded row count and a <c>+</c> when the row limit truncated the result.</summary>
    [ObservableProperty]
    public partial string Header { get; private set; }

    /// <summary>Gets the loaded row count shown after the title in a result tab ("2 rows"; the number has grouped digits and a <c>+</c> when the row limit truncated the result); empty for a message.</summary>
    [ObservableProperty]
    public partial string CountText { get; private set; } = "";

    /// <summary>Gets the editor of a single-table result, otherwise <see langword="null"/>.</summary>
    [ObservableProperty]
    public partial ResultEditorViewModel? Editor { get; private set; }

    /// <summary>Gets the keyboard and cell-edit logic shared by the heads; set together with <see cref="Editor"/>.</summary>
    public GridEditController? EditController { get; private set; }

    /// <summary>Gets the selection the heads and <see cref="EditController"/> share; <see langword="null"/> for a message.</summary>
    public GridSelection? Selection { get; private set; }

    /// <summary>Gets why the grid cannot be edited (<c>loading</c> while it streams), or <see langword="null"/> when it is editable or a message.</summary>
    [ObservableProperty]
    public partial string? ReadOnlyReason { get; private set; }

    /// <summary>Gets the grid the heads bind: the filtered view while <see cref="View"/> is active, otherwise the editor's grid when there is one, otherwise <see cref="Grid"/>.</summary>
    public IGridDataSource? DisplayGrid => View?.ActiveGrid ?? InnerGrid;

    internal IGridDataSource? InnerGrid => Editor?.Grid ?? (IGridDataSource?)Grid;

    /// <summary>Gets whether the result holds uncommitted grid edits.</summary>
    public bool HasPendingChanges => Editor?.HasPendingChanges == true;

    /// <summary>Gets whether this result is a grid or a message.</summary>
    public ResultKind Kind { get; }

    /// <summary>Gets the tab title, such as <c>Result 1</c>.</summary>
    public string Title { get; private set; }

    /// <summary>Gets the streaming rows of a <see cref="ResultKind.Grid"/> result, otherwise <see langword="null"/>.</summary>
    public StreamingGridDataSource? Grid { get; }

    /// <summary>Gets the text of a <see cref="ResultKind.Message"/> or <see cref="ResultKind.Messages"/> result, otherwise an empty string.</summary>
    public string Text { get; }

    internal void SetEditor(ResultEditorViewModel editor)
    {
        Selection ??= new GridSelection();
        EditController = new GridEditController(editor, Selection);
        Editor = editor;
        _baseReason = null;
        editor.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ResultEditorViewModel.HasPendingChanges))
            {
                OnPropertyChanged(nameof(HasPendingChanges));
                View?.NotifyCanChange();
                UpdateHeader();
            }
        };
        editor.Grid.IsViewActive = View?.IsActive == true;
        RefreshReason();
        View?.InnerChanged();
        OnPropertyChanged(nameof(DisplayGrid));
        UpdateHeader();
    }

    // Called by the view state after every change: the grid, the read-only reason and the selection follow it.
    internal void OnViewChanged()
    {
        if (Editor is not null)
            Editor.Grid.IsViewActive = View?.IsActive == true;
        RefreshReason();
        Selection?.Clear();
        OnPropertyChanged(nameof(DisplayGrid));
    }

    // Releases the filtered view when the result is replaced.
    internal void Release() => View?.Dispose();

    private void RefreshReason() => ReadOnlyReason = View?.IsActive == true ? UiText.Get("results.readOnly.filtered") : _baseReason;

    internal void SetTitle(string title)
    {
        Title = title;
        UpdateHeader();
    }

    internal void SetReadOnly(string reason)
    {
        _baseReason = reason;
        RefreshReason();
    }

    private void UpdateHeader()
    {
        CountText = Grid is null ? "" : UiText.FormatPlural("results.rowCount", (int)Math.Min(Grid.RowCount, int.MaxValue), DisplayFormat.Count(Grid.RowCount) + (Grid.IsTruncated ? "+" : ""));
        Header = Grid is null
            ? Title
            : $"{Title} ({CountText}){(HasPendingChanges ? " *" : "")}";
    }

    internal static ResultViewModel ForGrid(string title, StreamingGridDataSource grid, IDialogService dialogs, IUiDispatcher? dispatcher = null) => new(ResultKind.Grid, title, grid, "", dialogs, dispatcher);

    internal static ResultViewModel ForMessage(string title, string text, IDialogService dialogs) => new(ResultKind.Message, title, null, text, dialogs);

    internal static ResultViewModel ForFailure(string title, string text, IDialogService dialogs) => new(ResultKind.Message, title, null, text, dialogs) { IsFailure = true };

    /// <summary>Gets whether this message is the error of a statement that failed, so the head can offer "Fix with AI" on it.</summary>
    public bool IsFailure { get; private init; }

    internal static ResultViewModel ForScript(string title, ScriptReportViewModel report, IDialogService dialogs) => new(ResultKind.Script, title, null, "", dialogs) { Report = report };

    /// <summary>Gets the report of a <see cref="ResultKind.Script"/> result, otherwise <see langword="null"/>.</summary>
    public ScriptReportViewModel? Report { get; private init; }

    internal static ResultViewModel ForMessages(string title, string text, IDialogService dialogs) => new(ResultKind.Messages, title, null, text, dialogs);

    /// <summary>Raised by <see cref="CopyAsCommand"/>; the head puts the text on the clipboard and shows the notice, if any.</summary>
    public event Action<CopyAsRequest>? CopyRequested;

    internal DatabaseDialect Dialect { get; set; }

    /// <summary>Gets whether the selected rows can be copied in a format: there is a selection, and the SQL formats that key on the table have one.</summary>
    /// <param name="format">The format.</param>
    /// <returns><see langword="true"/> when <see cref="CopyAsCommand"/> would copy.</returns>
    public bool CanCopyAs(RowTextFormat format) =>
        Selection is { HasSelection: true } && DisplayGrid is not null && RowTextFormats.IsAvailable(format, Editor?.Target);

    /// <summary>Copies the selected rows to the clipboard in a format (formatted off the UI thread above 1,000 rows).</summary>
    /// <param name="format">The <see cref="RowTextFormat"/>.</param>
    /// <returns>A task finishing when <see cref="CopyRequested"/> has been raised.</returns>
    [RelayCommand]
    private async Task CopyAsAsync(RowTextFormat format)
    {
        if (!CanCopyAs(format) || Selection is not { } selection || DisplayGrid is not { } grid)
            return;
        var dialect = Dialect;
        var target = Editor?.Target;
        var rows = selection.LastRow(grid.RowCount) - selection.FirstRow(grid.RowCount) + 1;
        var result = rows > 1000
            ? await Task.Run(() => RowTextFormats.Format(format, selection, grid, dialect, target))
            : RowTextFormats.Format(format, selection, grid, dialect, target);
        if (result.Text.Length == 0)
            return;
        CopyRequested?.Invoke(new CopyAsRequest(result.Text, result.Capped ? UiText.Format("results.copyAs.capped", RowTextFormats.MaxRows) : null));
    }

    /// <summary>Gets the shapes of the last <see cref="ShowGeometryCommand"/>, or <see langword="null"/>; the head draws them.</summary>
    [ObservableProperty]
    public partial GeometryPreviewViewModel? Geometry { get; private set; }

    /// <summary>Reads the loaded values of a column as GeoJSON or WKT, one item per row (the row number is its id), into <see cref="Geometry"/>.</summary>
    /// <param name="column">The zero-based column index.</param>
    /// <returns>A task finishing when <see cref="Geometry"/> is set.</returns>
    [RelayCommand]
    private async Task ShowGeometryAsync(int column)
    {
        if (DisplayGrid is not { } grid || column < 0 || column >= grid.Columns.Count)
            return;
        var info = grid.Columns[column];
        var sources = new List<KeyValuePair<string, string>>();
        for (var row = 0L; row < grid.RowCount; row++)
            if (grid.GetCell(row, column) is { } cell && CellFormatter.Format(cell, info) is { Length: > 0 } text)
                sources.Add(new((row + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), text));
        Geometry = await GeometryPreviewViewModel.CreateAsync(sources);
    }

    [RelayCommand]
    private async Task ExportAsync(IResultExporter exporter)
    {
        ArgumentNullException.ThrowIfNull(exporter);
        if (Grid is null)
            return;
        if (!Grid.IsComplete)
        {
            await _dialogs.ShowErrorAsync(UiText.Get("results.exportFailed"), UiText.Get("results.exportLoading"));
            return;
        }

        // Export ignores filters: it writes every committed row of Grid, never the filtered view.
        // Grid is the committed result: the edits live in Editor.Grid and are never exported.
        if (Editor is { HasPendingChanges: true } editor
            && !await _dialogs.ConfirmAsync(UiText.Get("results.exportPending.title"), UiText.FormatPlural("results.exportPending.confirm", editor.PendingCount)))
            return;
        try
        {
            var path = await _dialogs.PickSaveFileAsync(Title, exporter.FileExtension);
            if (path is null)
                return;
            await ResultFileWriter.WriteAsync(exporter, Grid, path, CancellationToken.None);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            await _dialogs.ShowErrorAsync(UiText.Get("results.exportFailed"), ex.Message);
        }
    }

    private sealed class InlineDispatcher : IUiDispatcher
    {
        public static readonly InlineDispatcher Instance = new();

        public bool CheckAccess() => true;

        public void Post(Action action) => action();
    }
}
