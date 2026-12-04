using System.Diagnostics;
using System.Numerics;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Geometry;
using Microsoft.Graphics.Canvas.Text;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Squill.App.WinUI.Services;
using Squill.Core;
using Squill.Presentation;
using Squill.Presentation.Editing;
using Squill.Presentation.Keymap;
using Squill.Presentation.Localization;
using Squill.Presentation.Results;
using Windows.ApplicationModel.DataTransfer;
using Windows.Foundation;
using Windows.System;
using Windows.UI;

namespace Squill.App.WinUI.Controls;

/// <summary>Custom-drawn grid surface on Win2D: paints only the visible cells and header, with no per-cell or per-row objects.</summary>
public sealed partial class DataGridCanvas : Grid
{
    private const int SampleRows = 100;
    private const float CellPadding = 8;
    private const double ResizeTolerance = 4;
    private const float Unbounded = 10_000;
    private const long DoubleClickMs = 500;
    private const float StateBarWidth = 3;
    private const float KeyGlyphWidth = 14;
    private const float MarkWidth = 14;
    private const float ButtonWidth = 20;
    private const float ButtonsZone = ButtonWidth * 2;

    /// <summary>Width of the row-number column drawn left of the data columns.</summary>
    internal const double GutterWidth = 36;

    private readonly CanvasControl _canvas = new();
    private readonly LruCache<(string Text, Face Face, bool Struck, int Width), CanvasTextLayout> _text = new(4096, layout => layout.Dispose());
    private readonly GridLayout _layout;
    private IGridDataSource? _source;
    private GridColors? _colors;
    private double _scrollX;
    private double _scrollY;
    private bool _needsMeasure;
    private bool _userResized;
    private (double X, double Y)? _pendingScroll;
    private int _resizeColumn = -1;
    private double _resizeStartX;
    private double _resizeStartWidth;
    private bool _selecting;
    private long _lastPressTick;
    private Point _lastPressPoint;
    private GridEditController? _edit;
    private Faces? _faces;
    private int _hoverColumn = -1;
    // 0 none, 1 sort button (right), 2 filter button (left).
    private int _hoverButton;
    private int _sortColumn = -1;
    private bool _sortDescending;
    private HashSet<int> _filteredColumns = [];
    private HashSet<int> _foreignKeyColumns = [];
    private int _menuColumn = -1;
    private HashSet<int> _followColumns = [];
    private long _hoverRow = -1;
    private (long Row, int Column)? _hoverFollow;
    private (long Row, int Column)? _followMenuCell;
    private InputSystemCursor? _handCursor;
    private readonly ToolTip _followTip = new() { Placement = Microsoft.UI.Xaml.Controls.Primitives.PlacementMode.Mouse };

    /// <summary>Creates the canvas, reading the row height from the token resources.</summary>
    public DataGridCanvas()
    {
        var rowHeight = FindMerged(Application.Current.Resources, "SquillRowHeightStandard") is double d ? d : 26;
        _layout = new GridLayout(rowHeight, rowHeight);
        // A Grid without a background is not hit-testable: the wheel would only reach drawn children.
        Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent);
        Children.Add(_canvas);
        _canvas.Draw += OnDraw;
        _canvas.CreateResources += (_, _) => _text.Clear();
        _canvas.SizeChanged += (_, _) => SetScroll(_scrollX, _scrollY);
        _canvas.PointerWheelChanged += OnPointerWheelChanged;
        _canvas.PointerPressed += OnPointerPressed;
        _canvas.PointerMoved += OnPointerMoved;
        _canvas.PointerReleased += OnPointerReleased;
        _canvas.PointerExited += (_, _) =>
        {
            SetHover(-1, 0);
            SetFollowHover(-1, null);
        };
        _canvas.IsTabStop = true;
        _canvas.KeyDown += OnKeyDown;
        _canvas.CharacterReceived += OnCharacterReceived;
        _canvas.ActualThemeChanged += (_, _) =>
        {
            _colors = null;
            _faces = null;
            _text.Clear();
            _needsMeasure = true;
            _canvas.Invalidate();
        };
        _canvas.Unloaded += (_, _) =>
        {
            _text.Clear();
            _canvas.RemoveFromVisualTree();
        };
    }

    /// <summary>Raised when a long paste starts (<see langword="true"/>) and when it ends (<see langword="false"/>), so the host can show a busy popup.</summary>
    public event EventHandler<bool>? BusyChanged;

    /// <summary>Raised when the content extent, viewport or scroll offsets changed so hosts can update scroll bars.</summary>
    public event EventHandler? ScrollStateChanged;

    /// <summary>Gets or sets the data shown by the grid.</summary>
    public IGridDataSource? DataSource
    {
        get => _source;
        set
        {
            if (_source is not null)
            {
                _source.Changed -= OnSourceChanged;
            }

            _source = value;
            if (_source is not null)
            {
                _source.Changed += OnSourceChanged;
            }

            Selection.Clear();
            _userResized = false;
            _pendingScroll = null;
            _needsMeasure = true;
            _layout.SetColumnWidths([]);
            SetScroll(0, 0);
            _canvas.Invalidate();
        }
    }

    /// <summary>Raised when the user asks for the filter popup of a column (filter button, right click on the header, or the menu key).</summary>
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
    public HashSet<int> ForeignKeyColumns
    {
        get => _foreignKeyColumns;
        set
        {
            _foreignKeyColumns = value;
            _canvas.Invalidate();
        }
    }

    /// <summary>Raised when the user presses the foreign key button inside a cell; the host opens the referenced row or a choice menu.</summary>
    public event EventHandler<CellRequestedEventArgs>? FollowCellRequested;

    /// <summary>Gets or sets the columns whose cells may show the foreign key button.</summary>
    public HashSet<int> FollowColumns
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
                _needsMeasure = true;
            }

            _canvas.Invalidate();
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
            _canvas.Invalidate();
        }
    }

    /// <summary>Gets the point where the choice menu of a cell's button hangs, in surface coordinates.</summary>
    /// <param name="row">Grid row index.</param>
    /// <param name="column">Column index.</param>
    /// <returns>The bottom-left corner of the button box, or <see langword="null"/> when it is scrolled out.</returns>
    public Point? FollowAnchor(long row, int column) =>
        GridFollowButton.Box(_layout, row, column, _scrollX, _scrollY, _canvas.ActualWidth, BodyHeight, GutterWidth) is { } box ? new Point(box.X, box.Y + box.Height) : null;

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
            _canvas.Invalidate();
        }
    }

    /// <summary>Gets or sets whether the sort arrow points down.</summary>
    public bool SortDescending
    {
        get => _sortDescending;
        set
        {
            _sortDescending = value;
            _canvas.Invalidate();
        }
    }

    /// <summary>Gets or sets the columns whose header shows the filter funnel.</summary>
    public HashSet<int> FilteredColumns
    {
        get => _filteredColumns;
        set
        {
            _filteredColumns = value;
            _canvas.Invalidate();
        }
    }

    /// <summary>Gets or sets the column whose menu is open (its chevron stays visible), or -1.</summary>
    public int MenuColumn
    {
        get => _menuColumn;
        set
        {
            _menuColumn = value;
            _canvas.Invalidate();
        }
    }

    /// <summary>Gets the point under a column header where its menu is anchored, in surface coordinates.</summary>
    /// <param name="column">Column index.</param>
    /// <returns>The left edge of the header cell, at the header's bottom edge.</returns>
    public Point MenuAnchor(int column) => new(Math.Max(0, GutterWidth + _layout.ColumnLeft(column) - _scrollX), _layout.HeaderHeight);

    /// <summary>Gets or sets the selection; share the one given to <see cref="EditController"/> when editing.</summary>
    public GridSelection Selection { get; set; } = new();

    /// <summary>Gets or sets the cell-edit logic; <see langword="null"/> keeps the grid read-only.</summary>
    public GridEditController? EditController
    {
        get => _edit;
        set
        {
            _edit = value;
            _canvas.Invalidate();
        }
    }

    /// <summary>Gets or sets the service that reports paste errors.</summary>
    public IDialogService? Dialogs { get; set; }

    /// <summary>Gets the rectangle of a cell in surface coordinates, or <see langword="null"/> when it is scrolled out of the body.</summary>
    /// <param name="row">Grid row index.</param>
    /// <param name="column">Column index.</param>
    /// <returns>The visible cell rectangle.</returns>
    internal CellBox? CellRect(long row, int column) =>
        GridEditGeometry.EditorBox(_layout, row, column, _scrollX, _scrollY, _canvas.ActualWidth, BodyHeight, GutterWidth);

    /// <summary>Gets whether the drawing surface has the keyboard focus.</summary>
    public bool SurfaceHasFocus => _canvas.FocusState != FocusState.Unfocused;

    /// <summary>Gives keyboard focus back to the drawing surface.</summary>
    public void FocusSurface() => _canvas.Focus(FocusState.Programmatic);

    /// <summary>Redraws the surface.</summary>
    public void Redraw() => _canvas.Invalidate();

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
            _needsMeasure = false;
            _pendingScroll = null;
        }
        else if (_needsMeasure)
            _pendingScroll = (memo.ScrollX, memo.ScrollY);

        SetScroll(memo.ScrollX, memo.ScrollY);
        _canvas.Invalidate();
    }

    /// <summary>Gets the duration of the last draw callback, in milliseconds.</summary>
    public double LastRenderMs { get; private set; }

    /// <summary>Gets the visible body height below the header.</summary>
    public double BodyHeight => Math.Max(0, _canvas.ActualHeight - _layout.HeaderHeight);

    /// <summary>Gets the highest valid vertical scroll offset.</summary>
    public double MaxScrollY => _layout.MaxScrollY(_source?.RowCount ?? 0, BodyHeight);

    /// <summary>Gets the highest valid horizontal scroll offset.</summary>
    public double MaxScrollX => _layout.MaxScrollX(ViewportWidth);

    /// <summary>Gets the viewport width of the data columns (the surface minus the row-number column).</summary>
    public double ViewportWidth => Math.Max(0, _canvas.ActualWidth - GutterWidth);

    /// <summary>Raised after each draw callback finished.</summary>
    public event EventHandler? Drawn;

    private void OnDraw(CanvasControl sender, CanvasDrawEventArgs args)
    {
        var started = Stopwatch.GetTimestamp();
        var ds = args.DrawingSession;
        var c = _colors ??= ResolveColors();
        var width = (float)sender.ActualWidth;
        var height = (float)sender.ActualHeight;
        ds.Clear(c.Surface);
        if (_needsMeasure)
        {
            MeasureColumns(ds);
        }

        var source = _source;
        if (source is not null && _layout.ColumnCount > 0)
        {
            var (firstCol, endCol) = _layout.VisibleColumns(_scrollX, ViewportWidth);
            var (firstRow, endRow) = _layout.VisibleRows(_scrollY, BodyHeight, source.RowCount);
            for (var col = firstCol; col < endCol; col++)
            {
                DrawColumn(ds, source, c, col, (firstRow, endRow), height);
            }

            for (var row = firstRow; row < endRow; row++)
            {
                var y = (float)(_layout.HeaderHeight + ((row + 1) * _layout.RowHeight) - _scrollY - 0.5);
                ds.DrawLine((float)GutterWidth, y, width, y, c.BorderSubtle);
            }

            DrawGutter(ds, c, firstRow, endRow, height);
        }
        else
        {
            ds.FillRectangle(0, 0, width, (float)_layout.HeaderHeight, c.Raised);
        }

        var headerLine = (float)(_layout.HeaderHeight - 0.5);
        ds.DrawLine(0, headerLine, width, headerLine, c.Border);
        LastRenderMs = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        Drawn?.Invoke(this, EventArgs.Empty);
    }

    private void DrawColumn(CanvasDrawingSession ds, IGridDataSource source, GridColors c, int col, (long First, long End) rows, float height)
    {
        var left = (float)(GutterWidth + _layout.ColumnLeft(col) - _scrollX);
        var colWidth = (float)_layout.ColumnWidth(col);
        var headerHeight = (float)_layout.HeaderHeight;
        var rowHeight = (float)_layout.RowHeight;
        var info = source.Columns[col];
        var edit = _edit;
        var followCol = _followColumns.Contains(col) ? CanFollowCell : null;
        using (ds.CreateLayer(1f, new Rect(left, 0, colWidth, height)))
        {
            for (var row = rows.First; row < rows.End; row++)
            {
                var top = (float)(headerHeight + (row * rowHeight) - _scrollY);
                var state = edit?.GetRowState(row) ?? RowState.Unchanged;
                if (state == RowState.Inserted)
                {
                    ds.FillRectangle(left, top, colWidth, rowHeight, c.CellAdded);
                }
                else if (state == RowState.Deleted)
                {
                    ds.FillRectangle(left, top, colWidth, rowHeight, c.CellDeleted);
                }
                else if (edit is not null && GridEditGeometry.ModifiedCellTint(state, edit.IsCellModified(row, col)))
                {
                    ds.FillRectangle(left, top, colWidth, rowHeight, c.CellModified);
                }

                if (Selection.Contains(row, col, source.RowCount))
                {
                    ds.FillRectangle(left, top, colWidth, rowHeight, c.Selection);
                }

                var value = CellFormatter.FormatDisplay(source.GetCell(row, col), info);
                var placeholder = edit?.GetPlaceholder(row, col);
                var face = Face.Mono;
                var color = c.Text;
                if (placeholder is not null)
                {
                    value = placeholder;
                    face = Face.MonoItalic;
                    color = c.Muted;
                }
                else if (value is null)
                {
                    value = "NULL";
                    face = Face.MonoItalic;
                    color = c.CellNull;
                }
                else if (edit is not null && !edit.IsColumnEditable(col))
                {
                    color = c.Muted;
                }

                value = CellText.Preview(value);
                var layout = TextLayout(ds, value, face, state == RowState.Deleted);
                var follow = followCol is not null && state != RowState.Deleted && followCol(row, col);
                var room = (int)Math.Floor(GridFollowButton.TextRoom(colWidth, CellPadding, follow));
                if (room > 0 && layout.LayoutBounds.Width > room)
                {
                    layout = TextLayout(ds, value, face, state == RowState.Deleted, room);
                }

                var textWidth = (float)layout.LayoutBounds.Width;
                var x = IsNumeric(info) && face == Face.Mono ? Math.Max(left + CellPadding, left + colWidth - CellPadding - (follow ? (float)GridFollowButton.Width : 0) - textWidth) : left + CellPadding;
                ds.DrawTextLayout(layout, x, top + ((rowHeight - (float)layout.LayoutBounds.Height) / 2), color);
                if (follow && (row == _hoverRow || IsActiveCell(row, col) || _followMenuCell == (row, col)))
                {
                    DrawFollowButton(ds, c, row, col);
                }

                if (edit?.IsCellInvalid(row, col) == true)
                {
                    ds.DrawRectangle(left + 0.5f, top + 0.5f, colWidth - 1, rowHeight - 1, c.Danger, 1.5f);
                }
            }

            ds.FillRectangle(left, 0, colWidth, headerHeight, c.Raised);
            if (Selection.ContainsColumn(col))
            {
                ds.FillRectangle(left, 0, colWidth, headerHeight, c.Selection);
            }

            var headerX = left + CellPadding;
            if (edit?.IsKeyColumn(col) == true)
            {
                var cy = headerHeight / 2;
                using var diamond = CanvasGeometry.CreatePolygon(ds, [new Vector2(headerX + 4, cy - 4), new Vector2(headerX + 8, cy), new Vector2(headerX + 4, cy + 4), new Vector2(headerX, cy)]);
                ds.FillGeometry(diamond, c.Accent);
                headerX += KeyGlyphWidth;
            }

            var name = TextLayout(ds, info.Name, Face.UiSemibold);
            ds.DrawTextLayout(name, headerX, (headerHeight - (float)name.LayoutBounds.Height) / 2, c.HeaderText);
            var marksWidth = DrawMarks(ds, c, col, headerX + (float)name.LayoutBounds.Width + 4, headerHeight);
            var type = TextLayout(ds, info.DataTypeName, Face.MonoSmall);
            ds.DrawTextLayout(type, (float)GridEditGeometry.HeaderTypeX(headerX, name.LayoutBounds.Width + marksWidth), (headerHeight - (float)type.LayoutBounds.Height) / 2, c.Muted);
            if (col == _hoverColumn || col == _menuColumn)
            {
                DrawButtons(ds, c, col, left + colWidth - ButtonsZone, headerHeight);
            }
        }

        ds.DrawLine(left + colWidth - 0.5f, 0, left + colWidth - 0.5f, height, c.BorderSubtle);
    }

    private bool IsActiveCell(long row, int col) => Selection.HasSelection && Selection.ActiveRow == row && Selection.ActiveColumn == col;

    // The link-out arrow at the right edge of a cell; lit (pill and accent) while hovered or while its menu is open.
    private void DrawFollowButton(CanvasDrawingSession ds, GridColors c, long row, int col)
    {
        if (GridFollowButton.Box(_layout, row, col, _scrollX, _scrollY, _canvas.ActualWidth, BodyHeight, GutterWidth) is not { } box)
        {
            return;
        }

        var lit = _hoverFollow == (row, col) || _followMenuCell == (row, col);
        var cx = (float)Math.Round(box.X + (box.Width / 2)) + 0.5f;
        var cy = (float)Math.Round(box.Y + (box.Height / 2)) + 0.5f;
        if (lit)
        {
            const float Pill = (float)GridFollowButton.PillSize;
            ds.FillRoundedRectangle(cx - (Pill / 2), cy - (Pill / 2), Pill, Pill, 4, 4, c.AccentSoft);
        }

        var color = lit ? c.Accent : c.AccentLine;
        ds.DrawLine(cx - 4, cy + 4, cx + 4, cy - 4, color, 1.5f);
        ds.DrawLine(cx - 1, cy - 4, cx + 4, cy - 4, color, 1.5f);
        ds.DrawLine(cx + 4, cy - 4, cx + 4, cy + 1, color, 1.5f);
    }

    // Sort arrow then filter funnel after the column name; returns the width they take.
    private float DrawMarks(CanvasDrawingSession ds, GridColors c, int col, float x, float headerHeight)
    {
        var used = 0f;
        var cy = headerHeight / 2;
        if (col == _sortColumn)
        {
            var ax = x + 5;
            var (tip, tail) = _sortDescending ? (cy + 5, cy - 5) : (cy - 5, cy + 5);
            var wing = _sortDescending ? -3 : 3;
            ds.DrawLine(ax, tail, ax, tip, c.Text, 1.5f);
            ds.DrawLine(ax - 3, tip + wing, ax, tip, c.Text, 1.5f);
            ds.DrawLine(ax + 3, tip + wing, ax, tip, c.Text, 1.5f);
            used += MarkWidth;
        }

        if (_foreignKeyColumns.Contains(col))
        {
            var kx = x + used;
            ds.DrawCircle(kx + 3.5f, cy, 3, c.Muted, 1.5f);
            ds.DrawLine(kx + 6.5f, cy, kx + 12, cy, c.Muted, 1.5f);
            ds.DrawLine(kx + 10, cy, kx + 10, cy + 3, c.Muted, 1.5f);
            used += MarkWidth;
        }

        if (_filteredColumns.Contains(col))
        {
            var fx = x + used;
            using var funnel = CanvasGeometry.CreatePolygon(ds, [new Vector2(fx, cy - 5), new Vector2(fx + 10, cy - 5), new Vector2(fx + 6, cy), new Vector2(fx + 6, cy + 5), new Vector2(fx + 4, cy + 4), new Vector2(fx + 4, cy)]);
            ds.FillGeometry(funnel, c.Accent);
            used += MarkWidth;
        }

        return used;
    }

    // The filter button then the sort button, right edge of a hovered header; the hovered one (or the filter one while its popup is open) is lit.
    private void DrawButtons(CanvasDrawingSession ds, GridColors c, int col, float x, float headerHeight)
    {
        var cy = headerHeight / 2;
        var hover = col == _hoverColumn ? _hoverButton : 0;
        if (hover == 2 || col == _menuColumn)
        {
            ds.FillRoundedRectangle(x + 1, cy - 9, ButtonWidth - 2, 18, 4, 4, c.Selection);
        }

        if (hover == 1)
        {
            ds.FillRoundedRectangle(x + ButtonWidth + 1, cy - 9, ButtonWidth - 2, 18, 4, 4, c.Selection);
        }

        var sx = x + ButtonWidth + (ButtonWidth / 2);
        var sorted = col == _sortColumn;
        var color = sorted ? c.Accent : c.Text;
        if (!sorted || !_sortDescending)
        {
            ds.DrawLine(sx - 3, cy - 1.5f, sx, cy - 5, color, 1.5f);
            ds.DrawLine(sx, cy - 5, sx + 3, cy - 1.5f, color, 1.5f);
        }

        if (!sorted || _sortDescending)
        {
            ds.DrawLine(sx - 3, cy + 1.5f, sx, cy + 5, color, 1.5f);
            ds.DrawLine(sx, cy + 5, sx + 3, cy + 1.5f, color, 1.5f);
        }

        var fx = x + (ButtonWidth / 2) - 5;
        using var funnel = CanvasGeometry.CreatePolygon(ds, [new Vector2(fx, cy - 5), new Vector2(fx + 10, cy - 5), new Vector2(fx + 6, cy), new Vector2(fx + 6, cy + 5), new Vector2(fx + 4, cy + 4), new Vector2(fx + 4, cy)]);
        ds.FillGeometry(funnel, _filteredColumns.Contains(col) ? c.Accent : c.Text);
    }

    private void DrawGutter(CanvasDrawingSession ds, GridColors c, long firstRow, long endRow, float height)
    {
        var gutter = (float)GutterWidth;
        var rowHeight = (float)_layout.RowHeight;
        var headerHeight = (float)_layout.HeaderHeight;
        ds.FillRectangle(0, 0, gutter, height, c.Raised);
        for (var row = firstRow; row < endRow; row++)
        {
            var top = (float)(headerHeight + (row * rowHeight) - _scrollY);
            var state = _edit?.GetRowState(row) ?? RowState.Unchanged;
            var color = state switch { RowState.Inserted => c.Success, RowState.Deleted => c.Danger, _ => c.Muted };
            var text = TextLayout(ds, GridEditGeometry.GutterLabel(state, row), Face.MonoSmall);
            ds.DrawTextLayout(text, gutter - CellPadding - (float)text.LayoutBounds.Width, top + ((rowHeight - (float)text.LayoutBounds.Height) / 2), color);
            if (GridEditGeometry.StateBar(state, top, rowHeight, StateBarWidth) is { } bar)
            {
                ds.FillRectangle((float)bar.X, (float)bar.Y, (float)bar.Width, (float)bar.Height, state == RowState.Inserted ? c.Success : c.Danger);
            }

            ds.DrawLine(0, top + rowHeight - 0.5f, gutter, top + rowHeight - 0.5f, c.BorderSubtle);
        }

        ds.FillRectangle(0, 0, gutter, headerHeight, c.Raised);
        ds.DrawLine(gutter - 0.5f, 0, gutter - 0.5f, height, c.BorderSubtle);
    }

    private static bool IsNumeric(ColumnInfo info) =>
        Type.GetTypeCode(Nullable.GetUnderlyingType(info.ClrType) ?? info.ClrType) is >= TypeCode.SByte and <= TypeCode.Decimal;

    private CanvasTextLayout TextLayout(ICanvasResourceCreator creator, string text, Face face, bool struck = false, int width = 0)
    {
        if (!_text.TryGet((text, face, struck, width), out var layout))
        {
            var faces = _faces ??= ResolveFaces();
            // The layout copies the format, so a short-lived one is enough.
            using var format = new CanvasTextFormat { WordWrapping = CanvasWordWrapping.NoWrap };
            if (width > 0)
            {
                format.TrimmingGranularity = CanvasTextTrimmingGranularity.Character;
                format.TrimmingSign = CanvasTrimmingSign.Ellipsis;
            }

            switch (face)
            {
                case Face.UiSemibold:
                    format.FontFamily = faces.Ui;
                    format.FontSize = 13;
                    format.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
                    break;
                case Face.MonoSmall:
                    format.FontFamily = faces.Mono;
                    format.FontSize = 11;
                    break;
                case Face.MonoItalic:
                    format.FontFamily = faces.MonoItalic;
                    format.FontSize = faces.MonoSize;
                    format.FontStyle = Windows.UI.Text.FontStyle.Italic;
                    break;
                default:
                    format.FontFamily = faces.Mono;
                    format.FontSize = faces.MonoSize;
                    break;
            }

            layout = new CanvasTextLayout(creator, text, format, width > 0 ? width : Unbounded, (float)_layout.RowHeight);
            if (struck)
            {
                layout.SetStrikethrough(0, text.Length, true);
            }

            _text.Add((text, face, struck, width), layout);
        }

        return layout;
    }

    private static Faces ResolveFaces()
    {
        // Win2D takes one family, so keep the first entry of each token's fallback list (the bundled file for mono).
        static string First(string key)
        {
            var family = ((Microsoft.UI.Xaml.Media.FontFamily)FindMerged(Application.Current.Resources, key)!).Source.Split(',')[0].Trim();
            // Win2D resolves ms-appx URIs only for packaged apps; the files sit next to the executable.
            const string AppX = "ms-appx:///";
            if (!family.StartsWith(AppX, StringComparison.Ordinal))
            {
                return family;
            }

            var parts = family[AppX.Length..].Split('#');
            return new Uri(Path.Combine(AppContext.BaseDirectory, parts[0])).AbsoluteUri + "#" + parts[1];
        }

        var mono = First("SquillFontMono");
        var size = FindMerged(Application.Current.Resources, "SquillFontSizeMonoGrid") is double d ? (float)d : 12;
        return new Faces(First("SquillFontUi"), mono, mono.Replace("-Regular.ttf", "-Italic.ttf", StringComparison.Ordinal), size);
    }

    private void MeasureColumns(ICanvasResourceCreator creator)
    {
        _needsMeasure = false;
        var source = _source;
        if (source is null)
        {
            return;
        }

        var sample = (int)Math.Min(SampleRows, source.RowCount);
        var widths = new double[source.Columns.Count];
        for (var col = 0; col < widths.Length; col++)
        {
            var info = source.Columns[col];
            var header = TextLayout(creator, info.Name, Face.UiSemibold).LayoutBounds.Width + 6 + TextLayout(creator, info.DataTypeName, Face.MonoSmall).LayoutBounds.Width + KeyGlyphWidth + ButtonsZone;
            var values = 0.0;
            for (var row = 0; row < sample; row++)
            {
                var value = CellText.Preview(CellFormatter.FormatDisplay(source.GetCell(row, col), info) ?? "NULL");
                values = Math.Max(values, TextLayout(creator, value, Face.Mono).LayoutBounds.Width);
            }

            widths[col] = Math.Max(header, values + (_followColumns.Contains(col) ? GridFollowButton.Width : 0)) + (2 * CellPadding);
        }

        _layout.SetColumnWidths(widths);
        // The widths were unknown when a refresh asked for its scroll back: apply it now that the content extent is.
        var (x, y) = _pendingScroll ?? (_scrollX, _scrollY);
        _pendingScroll = null;
        SetScroll(x, y);
    }

    private void OnSourceChanged(object? sender, EventArgs e)
    {
        // Rows still streaming in: re-measure on the next draw until the sample is full, unless the user chose the widths.
        // A pending measure must survive, or a source swapped in with more than SampleRows rows keeps zero columns.
        _needsMeasure = _layout.NeedsMeasure(_needsMeasure, _source?.RowCount ?? 0, SampleRows, _userResized);
        SetScroll(_scrollX, _scrollY);
        _canvas.Invalidate();
    }

    private void SetScroll(double x, double y)
    {
        var newX = Math.Clamp(x, 0, MaxScrollX);
        var newY = Math.Clamp(y, 0, MaxScrollY);
        if (Math.Abs(newX - _scrollX) > 0.001 || Math.Abs(newY - _scrollY) > 0.001)
        {
            _scrollX = newX;
            _scrollY = newY;
            _canvas.Invalidate();
        }

        ScrollStateChanged?.Invoke(this, EventArgs.Empty);
    }

    private void OnPointerWheelChanged(object sender, PointerRoutedEventArgs e) => ScrollByWheel(e);

    /// <summary>Scrolls by a wheel or trackpad gesture; the host calls it for gestures over its scroll bars and editor too.</summary>
    /// <param name="e">The gesture; marked handled.</param>
    public void ScrollByWheel(PointerRoutedEventArgs e)
    {
        var properties = e.GetCurrentPoint(_canvas).Properties;
        var delta = properties.MouseWheelDelta / 120.0 * _layout.RowHeight * 3;
        if (properties.IsHorizontalMouseWheel)
        {
            SetScroll(_scrollX + delta, _scrollY);
        }
        else if (e.KeyModifiers.HasFlag(VirtualKeyModifiers.Shift))
        {
            SetScroll(_scrollX - delta, _scrollY);
        }
        else
        {
            SetScroll(_scrollX, _scrollY - delta);
        }

        e.Handled = true;
    }

    private void OnPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        var point = e.GetCurrentPoint(_canvas).Position;
        var column = point.Y <= _layout.HeaderHeight ? _layout.ResizeHandleAt(point.X - GutterWidth, _scrollX, ResizeTolerance) : -1;
        if (column >= 0)
        {
            _resizeColumn = column;
            _resizeStartX = point.X;
            _resizeStartWidth = _layout.ColumnWidth(column);
            _canvas.CapturePointer(e.Pointer);
            e.Handled = true;
            return;
        }

        _canvas.Focus(FocusState.Pointer);
        _edit?.Cancel();
        var shift = e.KeyModifiers.HasFlag(VirtualKeyModifiers.Shift);
        if (point.Y <= _layout.HeaderHeight)
        {
            var (hit, button) = HeaderHit(point);
            if (hit >= 0 && button == 1)
            {
                ColumnSortRequested?.Invoke(this, new ColumnMenuRequestedEventArgs(hit, MenuAnchor(hit)));
                e.Handled = true;
                return;
            }

            if (hit >= 0 && (button == 2 || e.GetCurrentPoint(_canvas).Properties.IsRightButtonPressed))
            {
                ColumnMenuRequested?.Invoke(this, new ColumnMenuRequestedEventArgs(hit, MenuAnchor(hit)));
                e.Handled = true;
                return;
            }

            var clicked = point.X < GutterWidth ? -1 : _layout.ColumnAt(point.X - GutterWidth + _scrollX);
            if (clicked >= 0)
            {
                Selection.SelectColumn(clicked, shift);
                _canvas.Invalidate();
            }
        }
        else
        {
            var properties = e.GetCurrentPoint(_canvas).Properties;
            if (properties.IsLeftButtonPressed && !properties.IsRightButtonPressed && FollowHit(point) is { } hit)
            {
                SelectAt(point, false);
                FollowCellRequested?.Invoke(this, new CellRequestedEventArgs(hit.Row, hit.Column, FollowAnchor(hit.Row, hit.Column) ?? point));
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
            var now = Environment.TickCount64;
            var doubleClick = now - _lastPressTick <= DoubleClickMs && Math.Abs(point.X - _lastPressPoint.X) <= ResizeTolerance && Math.Abs(point.Y - _lastPressPoint.Y) <= ResizeTolerance;
            _lastPressTick = doubleClick ? 0 : now;
            _lastPressPoint = point;
            if (doubleClick && _edit?.Begin() == true)
            {
                EnsureVisible(Selection.ActiveRow, Selection.ActiveColumn);
            }

            _selecting = true;
            _canvas.CapturePointer(e.Pointer);
        }

        e.Handled = true;
    }

    private void OnPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        var point = e.GetCurrentPoint(_canvas).Position;
        if (_resizeColumn >= 0)
        {
            _layout.SetColumnWidth(_resizeColumn, _resizeStartWidth + point.X - _resizeStartX);
            _userResized = true;
            SetScroll(_scrollX, _scrollY);
            _canvas.Invalidate();
            return;
        }

        if (_selecting)
        {
            SelectAt(point, true);
            return;
        }

        var (hover, button) = point.Y <= _layout.HeaderHeight ? HeaderHit(point) : (-1, 0);
        SetHover(hover, button);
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
            ProtectedCursor = _handCursor ??= InputSystemCursor.Create(InputSystemCursorShape.Hand);
            return;
        }

        var onHandle = point.Y <= _layout.HeaderHeight && _layout.ResizeHandleAt(point.X - GutterWidth, _scrollX, ResizeTolerance) >= 0;
        ProtectedCursor = onHandle ? InputSystemCursor.Create(InputSystemCursorShape.SizeWestEast) : null;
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

    // The cell whose button box holds the point and that has the button.
    private (long Row, int Column)? FollowHit(Point point)
    {
        if (_source is not { } source || _followColumns.Count == 0 || CanFollowCell is not { } can
            || GridFollowButton.CellAt(_layout, point.X, point.Y, _scrollX, _scrollY, source.RowCount, GutterWidth) is not { } cell
            || !_followColumns.Contains(cell.Column)
            || GridFollowButton.Box(_layout, cell.Row, cell.Column, _scrollX, _scrollY, _canvas.ActualWidth, BodyHeight, GutterWidth) is not { } box
            || !box.Contains(point.X, point.Y))
        {
            return null;
        }

        return _edit?.GetRowState(cell.Row) != RowState.Deleted && can(cell.Row, cell.Column) ? cell : null;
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
            // A tip set while the pointer is already over the canvas never opens by itself: open it explicitly.
            if (cell is { } c && FollowTip?.Invoke(c.Row, c.Column) is { } text)
            {
                _followTip.Content = text;
                ToolTipService.SetToolTip(_canvas, _followTip);
                _followTip.IsOpen = true;
            }
            else
            {
                _followTip.IsOpen = false;
                ToolTipService.SetToolTip(_canvas, null);
            }
        }

        _canvas.Invalidate();
    }

    private void SetHover(int column, int button)
    {
        if (column != _hoverColumn || button != _hoverButton)
        {
            _hoverColumn = column;
            _hoverButton = button;
            _canvas.Invalidate();
        }
    }

    private void OnPointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (_resizeColumn >= 0 || _selecting)
        {
            _resizeColumn = -1;
            _selecting = false;
            _canvas.ReleasePointerCapture(e.Pointer);
        }
    }

    private bool _busy;

    private void OnKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (_source is not { } source || _busy)
        {
            return;
        }

        var ctrl = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
        var shift = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
        if (e.Key == VirtualKey.Application || (shift && e.Key == VirtualKey.F10))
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

        var gesture = KeymapInput.From(e.Key);
        bool Is(string actionId) => gesture is { } g && KeymapInput.Service.Matches(actionId, g, KeymapScope.Grid);
        if (Is("grid.followForeignKey"))
        {
            ForeignKeyRequested?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
            return; // the host may have switched the grid to another result: no scroll or repaint on the old layout
        }
        else if (Is("grid.copyAgain"))
        {
            CopyAgainRequested?.Invoke(this, EventArgs.Empty);
        }
        else if (ctrl && e.Key == VirtualKey.C)
        {
            if (Selection.HasSelection)
            {
                var package = new DataPackage();
                package.SetText(Selection.ToTsv(source));
                Clipboard.SetContent(package);
            }
        }
        else if (_edit is { } edit && gesture is { } pressed && ApplyEditKey(edit, pressed))
        {
            // Handled below, like a navigation key.
        }
        else if (!ApplyKey(e.Key, ctrl, shift, source))
        {
            return;
        }

        e.Handled = true;
        EnsureVisible(Selection.ActiveRow, Selection.ActiveColumn);
        _canvas.Invalidate();
    }

    private void OnCharacterReceived(UIElement sender, CharacterReceivedRoutedEventArgs e)
    {
        if (!_busy && _edit is { } edit && !char.IsControl(e.Character) && edit.Begin(e.Character.ToString()))
        {
            e.Handled = true;
        }
    }

    private bool ApplyEditKey(GridEditController edit, Squill.Presentation.Keymap.KeyGesture gesture)
    {
        bool Is(string actionId) => KeymapInput.Service.Matches(actionId, gesture, KeymapScope.Grid);
        if (Is("grid.editCell"))
            return edit.Begin();
        if (Is("grid.deleteRows"))
            edit.DeleteSelectedRows();
        else if (Is("grid.clearCells"))
            edit.ClearSelection();
        else if (Is("grid.addRow") || Is("grid.addRowAlt"))
            edit.AddRow();
        else if (gesture is { Modifiers: GestureModifiers.Ctrl, Key: "V" })
            _ = PasteAsync(edit); // paste is a reserved gesture: the keymap cannot move it
        else
            return false;
        return true;
    }

    private async Task PasteAsync(GridEditController edit)
    {
        var content = Clipboard.GetContent();
        if (!content.Contains(StandardDataFormats.Text))
        {
            return;
        }

        var text = await content.GetTextAsync();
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

    private bool ApplyKey(VirtualKey key, bool ctrl, bool shift, IGridDataSource source)
    {
        var rows = source.RowCount;
        var cols = source.Columns.Count;
        var page = Math.Max(1, (long)(BodyHeight / _layout.RowHeight) - 1);
        (long Rows, long Cols)? delta = key switch
        {
            VirtualKey.Up => (-1, 0),
            VirtualKey.Down => (1, 0),
            VirtualKey.Left => (0, -1),
            VirtualKey.Right => (0, 1),
            VirtualKey.PageUp => (-page, 0),
            VirtualKey.PageDown => (page, 0),
            VirtualKey.Home => (ctrl ? -rows : 0, -cols),
            VirtualKey.End => (ctrl ? rows : 0, cols),
            _ => null,
        };
        if (delta is { } d)
        {
            Selection.Move(d.Rows, d.Cols, rows, cols, shift);
            return true;
        }

        if (ctrl && key == VirtualKey.A)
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
        _canvas.Invalidate();
    }

    private void EnsureVisible(long row, int column)
    {
        var top = row * _layout.RowHeight;
        var y = top < _scrollY ? top : top + _layout.RowHeight > _scrollY + BodyHeight ? top + _layout.RowHeight - BodyHeight : _scrollY;
        var left = _layout.ColumnLeft(column);
        var right = left + _layout.ColumnWidth(column);
        var width = ViewportWidth;
        var x = left < _scrollX ? left : right > _scrollX + width ? right - width : _scrollX;
        SetScroll(x, y);
    }

    private GridColors ResolveColors()
    {
        var key = _canvas.ActualTheme == ElementTheme.Light ? "Light" : "Default";
        var theme = (ResourceDictionary)FindThemeDictionary(Application.Current.Resources, key)!;
        Color Get(string name) => (Color)theme[name];
        return new GridColors(
            Get("SquillBgSurfaceColor"),
            Get("SquillBgRaisedColor"),
            Get("SquillFgColor"),
            Get("SquillFg2Color"),
            Get("SquillFg3Color"),
            Get("SquillBorderColor"),
            Get("SquillBorderSubtleColor"),
            Get("SquillSelectionColor"),
            Get("SquillAccentColor"),
            Get("SquillAccentLineColor"),
            Get("SquillAccentSoftColor"),
            Get("SquillSuccessColor"),
            Get("SquillDangerColor"),
            Get("SquillCellNullColor"),
            Get("SquillCellModifiedColor"),
            Get("SquillCellAddedColor"),
            Get("SquillCellDeletedColor"));
    }

    internal static object? FindMerged(ResourceDictionary dictionary, string key)
    {
        if (dictionary.TryGetValue(key, out var value))
        {
            return value;
        }

        return dictionary.MergedDictionaries.Select(merged => FindMerged(merged, key)).FirstOrDefault(found => found is not null);
    }

    internal static ResourceDictionary? FindThemeDictionary(ResourceDictionary dictionary, string key)
    {
        // Other merged dictionaries (the XAML controls resources) have their own "Default" and "Light" themes: match on one of our tokens.
        if (dictionary.ThemeDictionaries.TryGetValue(key, out var value) && value is ResourceDictionary theme && theme.ContainsKey("SquillBgSurfaceColor"))
        {
            return theme;
        }

        return dictionary.MergedDictionaries.Select(merged => FindThemeDictionary(merged, key)).FirstOrDefault(found => found is not null);
    }

    private enum Face
    {
        Mono,
        MonoItalic,
        MonoSmall,
        UiSemibold,
    }

    private sealed record Faces(string Ui, string Mono, string MonoItalic, float MonoSize);

    private sealed record GridColors(Color Surface, Color Raised, Color Text, Color HeaderText, Color Muted, Color Border, Color BorderSubtle, Color Selection, Color Accent, Color AccentLine, Color AccentSoft, Color Success, Color Danger, Color CellNull, Color CellModified, Color CellAdded, Color CellDeleted);
}

/// <summary>Data of <see cref="DataGridCanvas.ColumnMenuRequested"/>.</summary>
/// <param name="column">The column whose menu is requested.</param>
/// <param name="anchor">Where the menu hangs, in surface coordinates.</param>
public sealed class ColumnMenuRequestedEventArgs(int column, Point anchor) : EventArgs
{
    /// <summary>Gets the column whose menu is requested.</summary>
    public int Column { get; } = column;

    /// <summary>Gets where the menu hangs, in surface coordinates.</summary>
    public Point Anchor { get; } = anchor;
}

/// <summary>Data of <see cref="DataGridCanvas.FollowCellRequested"/>.</summary>
/// <param name="row">The row of the cell.</param>
/// <param name="column">The column of the cell.</param>
/// <param name="anchor">Where a choice menu hangs, in surface coordinates.</param>
public sealed class CellRequestedEventArgs(long row, int column, Point anchor) : EventArgs
{
    /// <summary>Gets the row of the cell.</summary>
    public long Row { get; } = row;

    /// <summary>Gets the column of the cell.</summary>
    public int Column { get; } = column;

    /// <summary>Gets where a choice menu hangs, in surface coordinates.</summary>
    public Point Anchor { get; } = anchor;
}

/// <summary>The scroll offsets and chosen column widths of a grid, kept across a refresh.</summary>
/// <param name="ScrollX">The horizontal scroll offset.</param>
/// <param name="ScrollY">The vertical scroll offset.</param>
/// <param name="Widths">The widths of the columns when the user resized one, else <see langword="null"/>.</param>
/// <param name="ColumnCount">The number of columns the memo was taken with.</param>
public readonly record struct GridViewMemo(double ScrollX, double ScrollY, double[]? Widths, int ColumnCount);
