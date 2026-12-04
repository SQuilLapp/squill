using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media;
using Squill.App.Avalonia.Services;
using Squill.Core;
using Squill.Presentation;
using Squill.Presentation.Editing;
using Squill.Presentation.Keymap;
using Squill.Presentation.Localization;
using Squill.Presentation.Results;

namespace Squill.App.Avalonia.Controls;

/// <summary>Custom-drawn grid surface: paints only the visible cells and header, with no per-cell or per-row objects.</summary>
public sealed class DataGridCanvas : Control
{
    private const int SampleRows = 100;
    private const double CellPadding = 8;
    private const double ResizeTolerance = 4;
    private const double StateBarWidth = 3;
    private const double KeyGlyphWidth = 14;
    private const double MarkWidth = 14;
    private const double ButtonWidth = 20;
    private const double ButtonsZone = ButtonWidth * 2;

    /// <summary>Width of the row-number column drawn left of the data columns.</summary>
    public const double GutterWidth = 36;

    /// <summary>Identifies the <see cref="DataSource"/> property.</summary>
    public static readonly StyledProperty<IGridDataSource?> DataSourceProperty =
        AvaloniaProperty.Register<DataGridCanvas, IGridDataSource?>(nameof(DataSource));

    /// <summary>Identifies the <see cref="EditController"/> property.</summary>
    public static readonly StyledProperty<GridEditController?> EditControllerProperty =
        AvaloniaProperty.Register<DataGridCanvas, GridEditController?>(nameof(EditController));

    /// <summary>Identifies the <see cref="Selection"/> property.</summary>
    public static readonly StyledProperty<GridSelection> SelectionProperty =
        AvaloniaProperty.Register<DataGridCanvas, GridSelection>(nameof(Selection), new GridSelection());

    private readonly LruCache<(string Text, IBrush Brush, Face Face, bool Struck, int Width), FormattedText> _text = new(4096);
    private readonly GridLayout _layout;
    private Faces? _faces;
    private IGridDataSource? _source;
    private double _scrollX;
    private double _scrollY;
    private int _measuredRows;
    private bool _userResized;
    private int _resizeColumn = -1;
    private double _resizeStartX;
    private double _resizeStartWidth;
    private GridBrushes? _brushes;
    private bool _selecting;
    private int _hoverColumn = -1;
    // 0 none, 1 sort button (right), 2 filter button (left).
    private int _hoverButton;
    private int _sortColumn = -1;
    private bool _sortDescending;
    private IReadOnlySet<int> _filteredColumns = new HashSet<int>();
    private IReadOnlySet<int> _foreignKeyColumns = new HashSet<int>();
    private int _menuColumn = -1;
    private IReadOnlySet<int> _followColumns = new HashSet<int>();
    private long _hoverRow = -1;
    private (long Row, int Column)? _hoverFollow;
    private (long Row, int Column)? _followMenuCell;
    private static readonly Cursor HandCursor = new(StandardCursorType.Hand);
    private static readonly Cursor ResizeCursor = new(StandardCursorType.SizeWestEast);

    /// <summary>Creates the canvas, reading the row height from the token resources.</summary>
    public DataGridCanvas()
    {
        ClipToBounds = true;
        Focusable = true;
        ActualThemeVariantChanged += (_, _) =>
        {
            _brushes = null;
            _faces = null;
            _text.Clear();
            InvalidateVisual();
        };
        _layout = new GridLayout(ResolveDouble("SquillRowHeightStandard", 26), ResolveDouble("SquillRowHeightStandard", 26));
    }

    private bool _busy;

    /// <summary>Raised when a long paste starts (<see langword="true"/>) and when it ends (<see langword="false"/>), so the host can show a busy popup.</summary>
    public event EventHandler<bool>? BusyChanged;

    /// <summary>Raised when the content extent, viewport or scroll offsets changed so hosts can update scroll bars.</summary>
    public event EventHandler? ScrollStateChanged;

    /// <summary>Raised when the user asks for the menu of a column (chevron, right click on the header, or the menu key).</summary>
    public event EventHandler<ColumnMenuRequestedEventArgs>? ColumnMenuRequested;

    /// <summary>Raised on a right click in the cells (<see cref="ColumnMenuRequestedEventArgs.Column"/> is -1) so that the host shows the copy menu.</summary>
    public event EventHandler<ColumnMenuRequestedEventArgs>? BodyMenuRequested;

    /// <summary>Raised by <c>Ctrl+B</c>: follow the foreign key of the active cell.</summary>
    public event EventHandler? ForeignKeyRequested;

    /// <summary>Gets the row of the cell that last received a press (the target of the right-click menu).</summary>
    public long PressedRow { get; private set; }

    /// <summary>Gets the column of the cell that last received a press.</summary>
    public int PressedColumn { get; private set; }

    /// <summary>Gets or sets the columns whose header shows the foreign key glyph.</summary>
    public IReadOnlySet<int> ForeignKeyColumns
    {
        get => _foreignKeyColumns;
        set
        {
            _foreignKeyColumns = value;
            InvalidateVisual();
        }
    }

    /// <summary>Raised when the user presses the foreign key button inside a cell; the host opens the referenced row or a choice menu.</summary>
    public event EventHandler<CellRequestedEventArgs>? FollowCellRequested;

    /// <summary>Gets or sets the columns whose cells may show the foreign key button.</summary>
    public IReadOnlySet<int> FollowColumns
    {
        get => _followColumns;
        set
        {
            if (_followColumns.SetEquals(value))
            {
                return;
            }

            _followColumns = value;
            if (!_userResized)
            {
                MeasureColumns();
            }

            InvalidateVisual();
        }
    }

    /// <summary>Gets or sets the test that tells whether a cell has the button; <see langword="null"/> means no button anywhere.</summary>
    public Func<long, int, bool>? CanFollowCell { get; set; }

    /// <summary>Gets or sets the function that returns the tooltip of the button of a cell.</summary>
    public Func<long, int, string?>? FollowTip { get; set; }

    /// <summary>Gets or sets the cell whose choice menu is open (its button stays lit), or <see langword="null"/>.</summary>
    public (long Row, int Column)? FollowMenuCell
    {
        get => _followMenuCell;
        set
        {
            _followMenuCell = value;
            InvalidateVisual();
        }
    }

    /// <summary>Gets the point where the choice menu of a cell's button hangs, in canvas coordinates.</summary>
    /// <param name="row">Grid row index.</param>
    /// <param name="column">Column index.</param>
    /// <returns>The bottom-left corner of the button box, or <see langword="null"/> when it is scrolled out.</returns>
    public Point? FollowAnchor(long row, int column) =>
        FollowBox(row, column) is { } box ? new Point(box.X, box.Y + box.Height) : null;

    /// <summary>Raised by <c>Ctrl+Shift+C</c>: copy the selection in the last chosen format.</summary>
    public event EventHandler? CopyAgainRequested;

    /// <summary>Raised when the user clicks the sort button of a column header; <see cref="ColumnMenuRequestedEventArgs.Anchor"/> is unused.</summary>
    public event EventHandler<ColumnMenuRequestedEventArgs>? ColumnSortRequested;

    /// <summary>Gets or sets the column whose header shows a sort arrow, or -1.</summary>
    public int SortColumn
    {
        get => _sortColumn;
        set
        {
            _sortColumn = value;
            InvalidateVisual();
        }
    }

    /// <summary>Gets or sets whether the sort arrow points down.</summary>
    public bool SortDescending
    {
        get => _sortDescending;
        set
        {
            _sortDescending = value;
            InvalidateVisual();
        }
    }

    /// <summary>Gets or sets the columns whose header shows the filter funnel.</summary>
    public IReadOnlySet<int> FilteredColumns
    {
        get => _filteredColumns;
        set
        {
            _filteredColumns = value;
            InvalidateVisual();
        }
    }

    /// <summary>Gets or sets the column whose menu is open (its chevron stays visible), or -1.</summary>
    public int MenuColumn
    {
        get => _menuColumn;
        set
        {
            _menuColumn = value;
            InvalidateVisual();
        }
    }

    /// <summary>Gets the point under a column header where its menu is anchored, in canvas coordinates.</summary>
    /// <param name="column">Column index.</param>
    /// <returns>The left edge of the header cell, at the header's bottom edge.</returns>
    public Point MenuAnchor(int column) => new(Math.Max(0, GutterWidth + _layout.ColumnLeft(column) - _scrollX), _layout.HeaderHeight);

    /// <summary>Gets or sets the data shown by the grid.</summary>
    public IGridDataSource? DataSource
    {
        get => GetValue(DataSourceProperty);
        set => SetValue(DataSourceProperty, value);
    }

    /// <summary>Gets or sets the selection; share the one given to <see cref="EditController"/> when editing.</summary>
    public GridSelection Selection
    {
        get => GetValue(SelectionProperty);
        set => SetValue(SelectionProperty, value);
    }

    /// <summary>Gets or sets the cell-edit logic; <see langword="null"/> keeps the grid read-only.</summary>
    public GridEditController? EditController
    {
        get => GetValue(EditControllerProperty);
        set => SetValue(EditControllerProperty, value);
    }

    /// <summary>Gets or sets the service that reports paste errors.</summary>
    public IDialogService? Dialogs { get; set; }

    /// <summary>Gets the rectangle of a cell in canvas coordinates, or <see langword="null"/> when it is scrolled out of the body.</summary>
    /// <param name="row">Grid row index.</param>
    /// <param name="column">Column index.</param>
    /// <returns>The visible cell rectangle.</returns>
    public Rect? CellRect(long row, int column)
    {
        if (column < 0 || column >= _layout.ColumnCount)
        {
            return null;
        }

        var rect = new Rect(
            GutterWidth + _layout.ColumnLeft(column) - _scrollX,
            _layout.HeaderHeight + (row * _layout.RowHeight) - _scrollY,
            _layout.ColumnWidth(column),
            _layout.RowHeight);
        var body = new Rect(GutterWidth, _layout.HeaderHeight, Math.Max(0, Bounds.Width - GutterWidth), BodyHeight);
        return body.Contains(rect.TopLeft) && body.Contains(new Point(rect.Left, rect.Bottom - 0.5)) ? rect : null;
    }

    /// <summary>Gets the geometry helper (read-only use).</summary>
    public GridLayout Layout => _layout;

    /// <summary>Gets or sets the horizontal scroll offset (clamped).</summary>
    public double ScrollX
    {
        get => _scrollX;
        set => SetScroll(value, _scrollY);
    }

    /// <summary>Gets or sets the vertical scroll offset (clamped).</summary>
    public double ScrollY
    {
        get => _scrollY;
        set => SetScroll(_scrollX, value);
    }

    /// <summary>Captures the scroll offsets and, when the user resized a column, the column widths, so a refresh can put the view back.</summary>
    /// <returns>The memo for <see cref="RestoreView"/>.</returns>
    public GridViewMemo SaveView()
    {
        double[]? widths = null;
        if (_userResized)
        {
            widths = new double[_layout.ColumnCount];
            for (var i = 0; i < widths.Length; i++)
                widths[i] = _layout.ColumnWidth(i);
        }

        return new GridViewMemo(_scrollX, _scrollY, widths, _layout.ColumnCount);
    }

    /// <summary>Puts back the scroll offsets (clamped) and the widths the user chose after the data source was replaced.</summary>
    /// <param name="memo">What <see cref="SaveView"/> returned for the previous data.</param>
    public void RestoreView(GridViewMemo memo)
    {
        var count = _source?.Columns.Count ?? 0;
        if (memo.Widths is { } widths && widths.Length == count && count == memo.ColumnCount)
        {
            _layout.SetColumnWidths(widths);
            _userResized = true;
        }

        SetScroll(memo.ScrollX, memo.ScrollY);
        InvalidateVisual();
    }

    /// <summary>Gets the duration of the last <see cref="Render"/> call, in milliseconds.</summary>
    public double LastRenderMs { get; private set; }

    /// <summary>Gets the visible body height below the header.</summary>
    public double BodyHeight => Math.Max(0, Bounds.Height - _layout.HeaderHeight);

    /// <summary>Gets the highest valid vertical scroll offset.</summary>
    public double MaxScrollY => _layout.MaxScrollY(_source?.RowCount ?? 0, BodyHeight);

    /// <summary>Gets the highest valid horizontal scroll offset.</summary>
    public double MaxScrollX => _layout.MaxScrollX(Bounds.Width - GutterWidth);

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == DataSourceProperty)
        {
            if (_source is not null)
            {
                _source.Changed -= OnSourceChanged;
            }

            _source = DataSource;
            if (_source is not null)
            {
                _source.Changed += OnSourceChanged;
            }

            Selection.Clear();
            _userResized = false;
            _measuredRows = -1;
            MeasureColumns();
            SetScroll(0, 0);
            InvalidateVisual();
        }
        else if (change.Property == EditControllerProperty || change.Property == SelectionProperty)
        {
            InvalidateVisual();
        }
        else if (change.Property == BoundsProperty)
        {
            SetScroll(_scrollX, _scrollY);
        }
    }

    /// <inheritdoc />
    public override void Render(DrawingContext context)
    {
        var started = Stopwatch.GetTimestamp();
        base.Render(context);
        var b = _brushes ??= ResolveBrushes();
        var width = Bounds.Width;
        context.FillRectangle(b.Surface, new Rect(0, 0, width, Bounds.Height));
        var source = _source;
        if (source is not null && _layout.ColumnCount > 0)
        {
            var edit = EditController;
            var dataWidth = Math.Max(0, width - GutterWidth);
            var (firstCol, endCol) = _layout.VisibleColumns(_scrollX, dataWidth);
            var (firstRow, endRow) = _layout.VisibleRows(_scrollY, BodyHeight, source.RowCount);
            var rowHeight = _layout.RowHeight;
            var headerHeight = _layout.HeaderHeight;
            using (context.PushClip(new Rect(GutterWidth, 0, dataWidth, Bounds.Height)))
            {
                for (var col = firstCol; col < endCol; col++)
                {
                    var followCol = _followColumns.Contains(col) ? CanFollowCell : null;
                    var left = GutterWidth + _layout.ColumnLeft(col) - _scrollX;
                    var colWidth = _layout.ColumnWidth(col);
                    var info = source.Columns[col];
                    using (context.PushClip(new Rect(left, 0, colWidth, Bounds.Height)))
                    {
                        for (var row = firstRow; row < endRow; row++)
                        {
                            DrawCell(context, b, source, edit, followCol, row, col, info, left, headerHeight + (row * rowHeight) - _scrollY, colWidth, rowHeight);
                        }

                        DrawHeader(context, b, edit, col, info, left, colWidth, headerHeight);
                    }

                    context.DrawLine(b.BorderSubtle, new Point(left + colWidth - 0.5, 0), new Point(left + colWidth - 0.5, Bounds.Height));
                }

                for (var row = firstRow; row < endRow; row++)
                {
                    var y = headerHeight + ((row + 1) * rowHeight) - _scrollY - 0.5;
                    context.DrawLine(b.BorderSubtle, new Point(GutterWidth, y), new Point(width, y));
                }
            }

            DrawGutter(context, b, edit, firstRow, endRow);
        }
        else
        {
            context.FillRectangle(b.Raised, new Rect(0, 0, width, _layout.HeaderHeight));
        }

        context.DrawLine(b.Border, new Point(0, _layout.HeaderHeight - 0.5), new Point(width, _layout.HeaderHeight - 0.5));
        LastRenderMs = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
    }

    private void DrawCell(DrawingContext context, GridBrushes b, IGridDataSource source, GridEditController? edit, Func<long, int, bool>? followCol, long row, int col, ColumnInfo info, double left, double top, double colWidth, double rowHeight)
    {
        var state = edit?.GetRowState(row) ?? RowState.Unchanged;
        var cell = new Rect(left, top, colWidth, rowHeight);
        if (state == RowState.Inserted)
        {
            context.FillRectangle(b.CellAdded, cell);
        }
        else if (state == RowState.Deleted)
        {
            context.FillRectangle(b.CellDeleted, cell);
        }
        else if (edit?.IsCellModified(row, col) == true)
        {
            context.FillRectangle(b.CellModified, cell);
        }

        if (Selection.Contains(row, col, source.RowCount))
        {
            context.FillRectangle(b.Selection, cell);
        }

        var value = CellFormatter.FormatDisplay(source.GetCell(row, col), info);
        var placeholder = edit?.GetPlaceholder(row, col);
        var face = Face.Mono;
        var brush = b.Text;
        if (placeholder is not null)
        {
            value = placeholder;
            face = Face.MonoItalic;
            brush = b.Muted;
        }
        else if (value is null)
        {
            value = "NULL";
            face = Face.MonoItalic;
            brush = b.CellNull;
        }
        else if (edit is not null && !edit.IsColumnEditable(col))
        {
            brush = b.Muted;
        }

        value = CellText.Preview(value);
        var struck = state == RowState.Deleted;
        var text = Text(value, brush, face, struck);
        var follow = followCol is not null && !struck && followCol(row, col);
        var room = (int)Math.Floor(GridFollowButton.TextRoom(colWidth, CellPadding, follow));
        if (room > 0 && text.Width > room)
        {
            text = Text(value, brush, face, struck, room);
        }

        var x = IsNumeric(info) && face == Face.Mono ? Math.Max(left + CellPadding, left + colWidth - CellPadding - (follow ? GridFollowButton.Width : 0) - text.Width) : left + CellPadding;
        context.DrawText(text, new Point(x, top + ((rowHeight - text.Height) / 2)));
        if (follow && (row == _hoverRow || IsActiveCell(row, col) || _followMenuCell == (row, col)))
        {
            DrawFollowButton(context, b, row, col);
        }

        if (edit?.IsCellInvalid(row, col) == true)
        {
            context.DrawRectangle(null, b.DangerPen, new Rect(left + 0.5, top + 0.5, colWidth - 1, rowHeight - 1));
        }
    }

    private bool IsActiveCell(long row, int col) => Selection.HasSelection && Selection.ActiveRow == row && Selection.ActiveColumn == col;

    private GridFollowButton.ButtonBox? FollowBox(long row, int column) =>
        GridFollowButton.Box(_layout, row, column, _scrollX, _scrollY, Math.Max(0, Bounds.Width - GutterWidth), BodyHeight, GutterWidth);

    // The link-out arrow at the right edge of a cell; lit (pill and accent) while hovered or while its menu is open.
    private void DrawFollowButton(DrawingContext context, GridBrushes b, long row, int col)
    {
        if (FollowBox(row, col) is not { } box)
        {
            return;
        }

        var lit = _hoverFollow == (row, col) || _followMenuCell == (row, col);
        var cx = Math.Round(box.X + (box.Width / 2)) + 0.5;
        var cy = Math.Round(box.Y + (box.Height / 2)) + 0.5;
        if (lit)
        {
            const double Pill = GridFollowButton.PillSize;
            context.DrawRectangle(b.AccentSoft, null, new RoundedRect(new Rect(cx - (Pill / 2), cy - (Pill / 2), Pill, Pill), 4));
        }

        var pen = lit ? b.AccentPen : b.AccentLinePen;
        context.DrawLine(pen, new Point(cx - 4, cy + 4), new Point(cx + 4, cy - 4));
        context.DrawLine(pen, new Point(cx - 1, cy - 4), new Point(cx + 4, cy - 4));
        context.DrawLine(pen, new Point(cx + 4, cy - 4), new Point(cx + 4, cy + 1));
    }

    private void DrawHeader(DrawingContext context, GridBrushes b, GridEditController? edit, int col, ColumnInfo info, double left, double colWidth, double headerHeight)
    {
        context.FillRectangle(b.Raised, new Rect(left, 0, colWidth, headerHeight));
        if (Selection.ContainsColumn(col))
        {
            context.FillRectangle(b.Selection, new Rect(left, 0, colWidth, headerHeight));
        }

        var x = left + CellPadding;
        if (edit?.IsKeyColumn(col) == true)
        {
            var cy = headerHeight / 2;
            var diamond = new StreamGeometry();
            using (var c = diamond.Open())
            {
                c.BeginFigure(new Point(x + 4, cy - 4), true);
                c.LineTo(new Point(x + 8, cy));
                c.LineTo(new Point(x + 4, cy + 4));
                c.LineTo(new Point(x, cy));
                c.EndFigure(true);
            }

            context.DrawGeometry(b.Accent, null, diamond);
            x += KeyGlyphWidth;
        }

        var name = Text(info.Name, b.HeaderText, Face.UiSemibold);
        context.DrawText(name, new Point(x, (headerHeight - name.Height) / 2));
        var marks = DrawMarks(context, b, col, x + name.Width + 4, headerHeight);
        var type = Text(info.DataTypeName, b.Muted, Face.MonoSmall);
        context.DrawText(type, new Point(x + name.Width + marks + 6, (headerHeight - type.Height) / 2));
        if (col == _hoverColumn || col == _menuColumn)
        {
            DrawButtons(context, b, col, left + colWidth - ButtonsZone, headerHeight);
        }
    }

    // Sort arrow then filter funnel after the column name; returns the width they take.
    private double DrawMarks(DrawingContext context, GridBrushes b, int col, double x, double headerHeight)
    {
        var used = 0d;
        var cy = headerHeight / 2;
        if (col == _sortColumn)
        {
            var ax = x + 5;
            var (tip, tail) = _sortDescending ? (cy + 5, cy - 5) : (cy - 5, cy + 5);
            var wing = _sortDescending ? -3 : 3;
            var pen = new Pen(b.Text, 1.5);
            context.DrawLine(pen, new Point(ax, tail), new Point(ax, tip));
            context.DrawLine(pen, new Point(ax - 3, tip + wing), new Point(ax, tip));
            context.DrawLine(pen, new Point(ax + 3, tip + wing), new Point(ax, tip));
            used += MarkWidth;
        }

        if (_foreignKeyColumns.Contains(col))
        {
            var kx = x + used;
            var pen = new Pen(b.Muted, 1.5);
            context.DrawEllipse(null, pen, new Point(kx + 3.5, cy), 3, 3);
            context.DrawLine(pen, new Point(kx + 6.5, cy), new Point(kx + 12, cy));
            context.DrawLine(pen, new Point(kx + 10, cy), new Point(kx + 10, cy + 3));
            used += MarkWidth;
        }

        if (_filteredColumns.Contains(col))
        {
            var fx = x + used;
            context.DrawGeometry(b.Accent, null, Funnel(fx, cy));
            used += MarkWidth;
        }

        return used;
    }

    // The filter button then the sort button, right edge of a hovered header; the hovered one (or the filter one while its popup is open) is lit.
    private void DrawButtons(DrawingContext context, GridBrushes b, int col, double x, double headerHeight)
    {
        var cy = headerHeight / 2;
        var hover = col == _hoverColumn ? _hoverButton : 0;
        if (hover == 2 || col == _menuColumn)
        {
            context.DrawRectangle(b.Selection, null, new RoundedRect(new Rect(x + 1, cy - 9, ButtonWidth - 2, 18), 4));
        }

        if (hover == 1)
        {
            context.DrawRectangle(b.Selection, null, new RoundedRect(new Rect(x + ButtonWidth + 1, cy - 9, ButtonWidth - 2, 18), 4));
        }

        var sx = x + ButtonWidth + (ButtonWidth / 2);
        var sorted = col == _sortColumn;
        var pen = new Pen(sorted ? b.Accent : b.Text, 1.5);
        if (!sorted || !_sortDescending)
        {
            context.DrawLine(pen, new Point(sx - 3, cy - 1.5), new Point(sx, cy - 5));
            context.DrawLine(pen, new Point(sx, cy - 5), new Point(sx + 3, cy - 1.5));
        }

        if (!sorted || _sortDescending)
        {
            context.DrawLine(pen, new Point(sx - 3, cy + 1.5), new Point(sx, cy + 5));
            context.DrawLine(pen, new Point(sx, cy + 5), new Point(sx + 3, cy + 1.5));
        }

        var fx = x + (ButtonWidth / 2) - 5;
        context.DrawGeometry(_filteredColumns.Contains(col) ? b.Accent : b.Text, null, Funnel(fx, cy));
    }

    // The filter funnel, 10 wide and 10 tall, its top-left corner at (x, cy - 5).
    private static StreamGeometry Funnel(double x, double cy)
    {
        var funnel = new StreamGeometry();
        using var c = funnel.Open();
        c.BeginFigure(new Point(x, cy - 5), true);
        c.LineTo(new Point(x + 10, cy - 5));
        c.LineTo(new Point(x + 6, cy));
        c.LineTo(new Point(x + 6, cy + 5));
        c.LineTo(new Point(x + 4, cy + 4));
        c.LineTo(new Point(x + 4, cy));
        c.EndFigure(true);
        return funnel;
    }

    private void DrawGutter(DrawingContext context, GridBrushes b, GridEditController? edit, long firstRow, long endRow)
    {
        var rowHeight = _layout.RowHeight;
        var headerHeight = _layout.HeaderHeight;
        using (context.PushClip(new Rect(0, 0, GutterWidth, Bounds.Height)))
        {
            context.FillRectangle(b.Raised, new Rect(0, 0, GutterWidth, Bounds.Height));
            for (var row = firstRow; row < endRow; row++)
            {
                var top = headerHeight + (row * rowHeight) - _scrollY;
                var state = edit?.GetRowState(row) ?? RowState.Unchanged;
                var label = state switch { RowState.Inserted => "+", RowState.Deleted => "-", _ => (row + 1).ToString(System.Globalization.CultureInfo.InvariantCulture) };
                var brush = state switch { RowState.Inserted => b.Success, RowState.Deleted => b.Danger, _ => b.Muted };
                var text = Text(label, brush, Face.MonoSmall);
                context.DrawText(text, new Point(GutterWidth - CellPadding - text.Width, top + ((rowHeight - text.Height) / 2)));
                if (state is RowState.Inserted or RowState.Deleted)
                {
                    context.FillRectangle(state == RowState.Inserted ? b.Success : b.Danger, new Rect(0, top, StateBarWidth, rowHeight));
                }

                context.DrawLine(b.BorderSubtle, new Point(0, top + rowHeight - 0.5), new Point(GutterWidth, top + rowHeight - 0.5));
            }

            context.FillRectangle(b.Raised, new Rect(0, 0, GutterWidth, headerHeight));
            context.DrawLine(b.BorderSubtle, new Point(GutterWidth - 0.5, 0), new Point(GutterWidth - 0.5, Bounds.Height));
        }
    }

    private static bool IsNumeric(ColumnInfo info) =>
        Type.GetTypeCode(Nullable.GetUnderlyingType(info.ClrType) ?? info.ClrType) is >= TypeCode.SByte and <= TypeCode.Decimal;

    /// <inheritdoc />
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        ScrollByWheel(e);
    }

    /// <summary>Scrolls by a wheel or trackpad gesture; the host calls it for gestures over its scroll bars and editor too.</summary>
    /// <param name="e">The gesture; marked handled.</param>
    public void ScrollByWheel(PointerWheelEventArgs e)
    {
        if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            SetScroll(_scrollX - (e.Delta.Y * _layout.RowHeight * 3), _scrollY);
        }
        else
        {
            SetScroll(_scrollX - (e.Delta.X * _layout.RowHeight * 3), _scrollY - (e.Delta.Y * _layout.RowHeight * 3));
        }

        e.Handled = true;
    }

    /// <inheritdoc />
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var point = e.GetPosition(this);
        Focus();
        var shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        EditController?.Cancel();
        if (point.Y > _layout.HeaderHeight)
        {
            var properties = e.GetCurrentPoint(this).Properties;
            if (properties.IsLeftButtonPressed && !properties.IsRightButtonPressed && FollowHit(point) is { } followed)
            {
                SelectAt(point, false);
                FollowCellRequested?.Invoke(this, new CellRequestedEventArgs(followed.Row, followed.Column, FollowAnchor(followed.Row, followed.Column) ?? point));
                e.Handled = true;
                return; // the host may have switched the grid to another result: no capture, edit or scroll on the old layout
            }

            if (properties.IsRightButtonPressed)
            {
                SelectAt(point, false, true);
                BodyMenuRequested?.Invoke(this, new ColumnMenuRequestedEventArgs(-1, point));
                e.Handled = true;
                return;
            }

            SelectAt(point, shift);
            if (e.ClickCount == 2 && EditController is { } doubleClicked && doubleClicked.Begin())
            {
                EnsureVisible(Selection.ActiveRow, Selection.ActiveColumn);
            }

            _selecting = true;
            e.Pointer.Capture(this);
            return;
        }

        var column = _layout.ResizeHandleAt(point.X - GutterWidth, _scrollX, ResizeTolerance);
        if (column < 0 && HeaderHit(point) is (var sortHit and >= 0, 1))
        {
            ColumnSortRequested?.Invoke(this, new ColumnMenuRequestedEventArgs(sortHit, MenuAnchor(sortHit)));
            e.Handled = true;
            return;
        }

        if (column < 0 && HeaderHit(point) is (var hit and >= 0, var button)
            && (button == 2 || e.GetCurrentPoint(this).Properties.IsRightButtonPressed))
        {
            ColumnMenuRequested?.Invoke(this, new ColumnMenuRequestedEventArgs(hit, MenuAnchor(hit)));
            e.Handled = true;
            return;
        }

        if (column >= 0)
        {
            _resizeColumn = column;
            _resizeStartX = point.X;
            _resizeStartWidth = _layout.ColumnWidth(column);
            e.Pointer.Capture(this);
            e.Handled = true;
            return;
        }

        var clicked = point.X < GutterWidth ? -1 : _layout.ColumnAt(point.X - GutterWidth + _scrollX);
        if (clicked >= 0)
        {
            Selection.SelectColumn(clicked, shift);
            InvalidateVisual();
        }
    }

    /// <inheritdoc />
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var point = e.GetPosition(this);
        if (_selecting)
        {
            SelectAt(point, true);
            return;
        }

        if (_resizeColumn >= 0)
        {
            _layout.SetColumnWidth(_resizeColumn, _resizeStartWidth + point.X - _resizeStartX);
            _userResized = true;
            SetScroll(_scrollX, _scrollY);
            InvalidateVisual();
            ScrollStateChanged?.Invoke(this, EventArgs.Empty);
            return;
        }

        var (hover, hoverButton) = point.Y <= _layout.HeaderHeight ? HeaderHit(point) : (-1, 0);
        SetHover(hover, hoverButton);
        var onFollow = false;
        if (_followColumns.Count > 0 && CanFollowCell is not null)
        {
            var cell = point.Y > _layout.HeaderHeight && _source is { } src ? GridFollowButton.CellAt(_layout, point.X, point.Y, _scrollX, _scrollY, src.RowCount, GutterWidth) : null;
            var hit = FollowHit(point);
            onFollow = hit is not null;
            SetFollowHover(cell?.Row ?? -1, hit);
        }

        if (onFollow)
        {
            Cursor = HandCursor;
            return;
        }

        var onHandle = point.Y <= _layout.HeaderHeight && _layout.ResizeHandleAt(point.X - GutterWidth, _scrollX, ResizeTolerance) >= 0;
        Cursor = onHandle ? ResizeCursor : null;
    }

    /// <inheritdoc />
    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        SetHover(-1, 0);
        SetFollowHover(-1, null);
    }

    // The cell whose button box holds the point and that has the button.
    private (long Row, int Column)? FollowHit(Point point)
    {
        if (_source is not { } source || _followColumns.Count == 0 || CanFollowCell is not { } can
            || GridFollowButton.CellAt(_layout, point.X, point.Y, _scrollX, _scrollY, source.RowCount, GutterWidth) is not { } cell
            || !_followColumns.Contains(cell.Column)
            || FollowBox(cell.Row, cell.Column) is not { } box
            || !box.Contains(point.X, point.Y))
        {
            return null;
        }

        return EditController?.GetRowState(cell.Row) != RowState.Deleted && can(cell.Row, cell.Column) ? cell : null;
    }

    private void SetFollowHover(long row, (long Row, int Column)? cell)
    {
        if (row == _hoverRow && cell == _hoverFollow)
        {
            return;
        }

        var tipChanged = cell != _hoverFollow;
        _hoverRow = row;
        _hoverFollow = cell;
        if (tipChanged)
        {
            ToolTip.SetTip(this, cell is { } c ? FollowTip?.Invoke(c.Row, c.Column) : null);
        }

        InvalidateVisual();
    }

    // The column under a header point and the button under it (0 none, 1 sort, 2 filter); the resize handle wins over the buttons.
    private (int Column, int Button) HeaderHit(Point point)
    {
        if (point.X < GutterWidth || _layout.ResizeHandleAt(point.X - GutterWidth, _scrollX, ResizeTolerance) >= 0)
        {
            return (-1, 0);
        }

        var column = _layout.ColumnAt(point.X - GutterWidth + _scrollX);
        if (column < 0)
        {
            return (-1, 0);
        }

        var right = GutterWidth + _layout.ColumnLeft(column) + _layout.ColumnWidth(column) - _scrollX;
        var from = right - ButtonsZone;
        return (column, point.X < from ? 0 : point.X < from + ButtonWidth ? 2 : 1);
    }

    private void SetHover(int column, int button)
    {
        if (column != _hoverColumn || button != _hoverButton)
        {
            _hoverColumn = column;
            _hoverButton = button;
            InvalidateVisual();
        }
    }

    /// <inheritdoc />
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_selecting)
        {
            _selecting = false;
            e.Pointer.Capture(null);
        }

        if (_resizeColumn >= 0)
        {
            _resizeColumn = -1;
            e.Pointer.Capture(null);
        }
    }

    /// <inheritdoc />
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var source = _source;
        if (source is null || _busy)
        {
            return;
        }

        var ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        if (e.Key == Key.Apps || (e.Key == Key.F10 && e.KeyModifiers.HasFlag(KeyModifiers.Shift)))
        {
            // The keyboard path to the column menu: the active column, or the first one.
            var target = Selection.HasSelection ? Selection.ActiveColumn : 0;
            if (target >= 0 && target < source.Columns.Count)
            {
                EnsureVisible(Selection.ActiveRow, target);
                ColumnMenuRequested?.Invoke(this, new ColumnMenuRequestedEventArgs(target, MenuAnchor(target)));
                e.Handled = true;
            }

            return;
        }

        if (KeymapInput.Matches("grid.followForeignKey", e, KeymapScope.Grid))
        {
            ForeignKeyRequested?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
            return;
        }

        if (KeymapInput.Matches("grid.copyAgain", e, KeymapScope.Grid))
        {
            CopyAgainRequested?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
            return;
        }

        if (ctrl && e.Key == Key.C)
        {
            _ = CopySelectionAsync(source);
            e.Handled = true;
            return;
        }

        var shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        if (EditController is { } edit && ApplyEditKey(edit, e, ctrl))
        {
            e.Handled = true;
            EnsureVisible(Selection.ActiveRow, Selection.ActiveColumn);
            InvalidateVisual();
            return;
        }

        if (ApplyKey(e.Key, ctrl, shift, source))
        {
            e.Handled = true;
            EnsureVisible(Selection.ActiveRow, Selection.ActiveColumn);
            InvalidateVisual();
        }
    }

    /// <inheritdoc />
    protected override void OnTextInput(TextInputEventArgs e)
    {
        base.OnTextInput(e);
        if (!_busy && EditController is { } edit && !string.IsNullOrEmpty(e.Text) && !char.IsControl(e.Text[0]) && edit.Begin(e.Text))
        {
            e.Handled = true;
        }
    }

    private bool ApplyEditKey(GridEditController edit, KeyEventArgs e, bool ctrl)
    {
        bool Is(string actionId) => KeymapInput.Matches(actionId, e, KeymapScope.Grid);
        if (Is("grid.editCell"))
            return edit.Begin();
        if (Is("grid.deleteRows"))
            edit.DeleteSelectedRows();
        else if (Is("grid.clearCells"))
            edit.ClearSelection();
        else if (Is("grid.addRow") || Is("grid.addRowAlt"))
            edit.AddRow();
        else if (e.Key == Key.V && ctrl)
            _ = PasteAsync(edit); // paste is a reserved gesture: the keymap cannot move it
        else
            return false;
        return true;
    }

    private Task PasteAsync(GridEditController edit) =>
        TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard ? PasteClipboardAsync(edit, clipboard) : Task.CompletedTask;

    private async Task PasteClipboardAsync(GridEditController edit, IClipboard clipboard)
    {
        if (await clipboard.TryGetTextAsync() is { } text)
        {
            await PasteTextAsync(edit, text);
        }
    }

    // A long text shows the busy popup while the controller does its heavy work off the UI thread.
    internal async Task PasteTextAsync(GridEditController edit, string text)
    {
        string? error;
        if (LongPaste.IsLong(text))
        {
            _busy = true;
            BusyChanged?.Invoke(this, true);
            try
            {
                error = await edit.PasteAsync(text, CancellationToken.None);
            }
            finally
            {
                _busy = false;
                BusyChanged?.Invoke(this, false);
            }
        }
        else
        {
            error = edit.Paste(text);
        }

        if (error is not null && Dialogs is { } dialogs)
        {
            await dialogs.ShowErrorAsync(UiText.Get("results.paste"), error);
        }
    }

    private async Task CopySelectionAsync(IGridDataSource source)
    {
        if (Selection.HasSelection && TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
        {
            await clipboard.SetTextAsync(Selection.ToTsv(source));
        }
    }

    private bool ApplyKey(Key key, bool ctrl, bool shift, IGridDataSource source)
    {
        var rows = source.RowCount;
        var cols = source.Columns.Count;
        var page = Math.Max(1, (long)(BodyHeight / _layout.RowHeight) - 1);
        (long Rows, long Cols)? delta = key switch
        {
            Key.Up => (-1, 0),
            Key.Down => (1, 0),
            Key.Left => (0, -1),
            Key.Right => (0, 1),
            Key.PageUp => (-page, 0),
            Key.PageDown => (page, 0),
            Key.Home => (ctrl ? -rows : 0, -cols),
            Key.End => (ctrl ? rows : 0, cols),
            _ => null,
        };
        if (delta is { } d)
        {
            Selection.Move(d.Rows, d.Cols, rows, cols, shift);
            return true;
        }

        if (ctrl && key == Key.A)
        {
            Selection.SelectAll(rows, cols);
            return true;
        }

        return false;
    }

    private void SelectAt(Point point, bool extend, bool keepSelection = false)
    {
        var source = _source;
        if (source is null || source.RowCount == 0 || source.Columns.Count == 0)
        {
            return;
        }

        var column = _layout.ColumnAt(point.X - GutterWidth + _scrollX);
        if (column < 0)
        {
            column = point.X - GutterWidth + _scrollX < 0 ? 0 : source.Columns.Count - 1;
        }

        var row = Math.Clamp((long)((point.Y - _layout.HeaderHeight + _scrollY) / _layout.RowHeight), 0, source.RowCount - 1);
        PressedRow = row;
        PressedColumn = column;
        if (keepSelection && Selection.Contains(row, column, source.RowCount))
        {
            return;
        }

        Selection.SelectCell(row, column, extend);
        InvalidateVisual();
    }

    private void EnsureVisible(long row, int column)
    {
        var top = row * _layout.RowHeight;
        var y = top < _scrollY ? top : top + _layout.RowHeight > _scrollY + BodyHeight ? top + _layout.RowHeight - BodyHeight : _scrollY;
        var left = _layout.ColumnLeft(column);
        var right = left + _layout.ColumnWidth(column);
        var visibleWidth = Bounds.Width - GutterWidth;
        var x = left < _scrollX ? left : right > _scrollX + visibleWidth ? right - visibleWidth : _scrollX;
        SetScroll(x, y);
    }

    private void OnSourceChanged(object? sender, EventArgs e)
    {
        if (!_userResized && _measuredRows < SampleRows && (_source?.RowCount ?? 0) > _measuredRows)
        {
            MeasureColumns();
        }

        SetScroll(_scrollX, _scrollY);
        InvalidateVisual();
        ScrollStateChanged?.Invoke(this, EventArgs.Empty);
    }

    private void MeasureColumns()
    {
        var source = _source;
        if (source is null)
        {
            _layout.SetColumnWidths([]);
            return;
        }

        var brush = (_brushes ??= ResolveBrushes()).Text;
        var sample = (int)Math.Min(SampleRows, source.RowCount);
        var widths = new double[source.Columns.Count];
        for (var col = 0; col < widths.Length; col++)
        {
            var info = source.Columns[col];
            var header = Text(info.Name, brush, Face.UiSemibold).Width + 6 + Text(info.DataTypeName, brush, Face.MonoSmall).Width + KeyGlyphWidth + ButtonsZone;
            var values = 0d;
            for (var row = 0; row < sample; row++)
            {
                var value = CellText.Preview(CellFormatter.FormatDisplay(source.GetCell(row, col), info) ?? "NULL");
                values = Math.Max(values, Text(value, brush, Face.Mono).Width);
            }

            widths[col] = Math.Max(header, values + (_followColumns.Contains(col) ? GridFollowButton.Width : 0)) + (2 * CellPadding);
        }

        _layout.SetColumnWidths(widths);
        _measuredRows = sample;
    }

    private FormattedText Text(string text, IBrush brush, Face face, bool struck = false, int width = 0)
    {
        if (!_text.TryGet((text, brush, face, struck, width), out var formatted))
        {
            var faces = _faces ??= ResolveFaces();
            var (typeface, size) = face switch
            {
                Face.UiSemibold => (faces.UiSemibold, 13d),
                Face.MonoSmall => (faces.Mono, 11d),
                Face.MonoItalic => (faces.MonoItalic, faces.MonoSize),
                _ => (faces.Mono, faces.MonoSize),
            };
            formatted = new FormattedText(text, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, size, brush);
            if (width > 0)
            {
                formatted.MaxTextWidth = width;
                formatted.MaxLineCount = 1;
                formatted.Trimming = TextTrimming.CharacterEllipsis;
            }

            if (struck)
            {
                formatted.SetTextDecorations(TextDecorations.Strikethrough);
            }

            _text.Add((text, brush, face, struck, width), formatted);
        }

        return formatted;
    }

    private void SetScroll(double x, double y)
    {
        var newX = Math.Clamp(x, 0, MaxScrollX);
        var newY = Math.Clamp(y, 0, MaxScrollY);
        if (Math.Abs(newX - _scrollX) > 0.001 || Math.Abs(newY - _scrollY) > 0.001)
        {
            _scrollX = newX;
            _scrollY = newY;
            InvalidateVisual();
        }

        ScrollStateChanged?.Invoke(this, EventArgs.Empty);
    }

    private GridBrushes ResolveBrushes() => new(
        ResolveBrush("SquillBgSurfaceBrush"),
        ResolveBrush("SquillBgRaisedBrush"),
        ResolveBrush("SquillFgBrush"),
        ResolveBrush("SquillFg2Brush"),
        ResolveBrush("SquillFg3Brush"),
        new Pen(ResolveBrush("SquillBorderBrush")),
        new Pen(ResolveBrush("SquillBorderSubtleBrush")),
        ResolveBrush("SquillSelectionBrush"),
        ResolveBrush("SquillAccentBrush"),
        ResolveBrush("SquillAccentSoftBrush"),
        new Pen(ResolveBrush("SquillAccentBrush"), 1.5),
        new Pen(ResolveBrush("SquillAccentLineBrush"), 1.5),
        ResolveBrush("SquillSuccessBrush"),
        ResolveBrush("SquillDangerBrush"),
        ResolveBrush("SquillCellNullBrush"),
        ResolveBrush("SquillCellModifiedBrush"),
        ResolveBrush("SquillCellAddedBrush"),
        ResolveBrush("SquillCellDeletedBrush"),
        new Pen(ResolveBrush("SquillDangerBrush"), 1.5));

    private Faces ResolveFaces()
    {
        var ui = ResolveFont("SquillFontUi");
        var mono = ResolveFont("SquillFontMono");
        return new Faces(
            new Typeface(ui, FontStyle.Normal, FontWeight.SemiBold),
            new Typeface(mono),
            new Typeface(mono, FontStyle.Italic),
            ResolveDouble("SquillFontSizeMonoGrid", 12));
    }

    private FontFamily ResolveFont(string key) =>
        this.TryFindResource(key, ActualThemeVariant, out var value) && value is FontFamily family ? family : FontFamily.Default;

    private IBrush ResolveBrush(string key) =>
        this.TryFindResource(key, ActualThemeVariant, out var value) && value is IBrush brush ? brush : FallbackBrush;

    private double ResolveDouble(string key, double fallback) =>
        this.TryFindResource(key, ActualThemeVariant, out var value) && value is double d ? d : fallback;

    private static readonly IBrush FallbackBrush = Brushes.Gray;

    private enum Face
    {
        Mono,
        MonoItalic,
        MonoSmall,
        UiSemibold,
    }

    private sealed record Faces(Typeface UiSemibold, Typeface Mono, Typeface MonoItalic, double MonoSize);

    private sealed record GridBrushes(IBrush Surface, IBrush Raised, IBrush Text, IBrush HeaderText, IBrush Muted, Pen Border, Pen BorderSubtle, IBrush Selection, IBrush Accent, IBrush AccentSoft, Pen AccentPen, Pen AccentLinePen, IBrush Success, IBrush Danger, IBrush CellNull, IBrush CellModified, IBrush CellAdded, IBrush CellDeleted, Pen DangerPen);
}

/// <summary>Data of <see cref="DataGridCanvas.ColumnMenuRequested"/>.</summary>
/// <param name="column">The column whose menu is requested.</param>
/// <param name="anchor">Where the menu hangs, in canvas coordinates.</param>
public sealed class ColumnMenuRequestedEventArgs(int column, Point anchor) : EventArgs
{
    /// <summary>Gets the column whose menu is requested.</summary>
    public int Column { get; } = column;

    /// <summary>Gets where the menu hangs, in canvas coordinates.</summary>
    public Point Anchor { get; } = anchor;
}

/// <summary>Data of <see cref="DataGridCanvas.FollowCellRequested"/>.</summary>
/// <param name="row">The row of the cell.</param>
/// <param name="column">The column of the cell.</param>
/// <param name="anchor">Where a choice menu hangs, in canvas coordinates.</param>
public sealed class CellRequestedEventArgs(long row, int column, Point anchor) : EventArgs
{
    /// <summary>Gets the row of the cell.</summary>
    public long Row { get; } = row;

    /// <summary>Gets the column of the cell.</summary>
    public int Column { get; } = column;

    /// <summary>Gets where a choice menu hangs, in canvas coordinates.</summary>
    public Point Anchor { get; } = anchor;
}

/// <summary>The scroll offsets and chosen column widths of a grid, kept across a refresh.</summary>
/// <param name="ScrollX">The horizontal scroll offset.</param>
/// <param name="ScrollY">The vertical scroll offset.</param>
/// <param name="Widths">The widths of the columns when the user resized one, else <see langword="null"/>.</param>
/// <param name="ColumnCount">The number of columns the memo was taken with.</param>
public readonly record struct GridViewMemo(double ScrollX, double ScrollY, double[]? Widths, int ColumnCount);
