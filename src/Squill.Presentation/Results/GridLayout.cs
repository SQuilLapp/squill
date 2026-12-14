namespace Squill.Presentation.Results;

/// <summary>Pure geometry of the virtualized grid: column offsets, visible ranges and hit-testing, with no UI types.</summary>
public sealed class GridLayout
{
    /// <summary>Smallest column width in device-independent pixels.</summary>
    public const double MinColumnWidth = 60;

    /// <summary>Largest column width in device-independent pixels.</summary>
    public const double MaxColumnWidth = 400;

    private double[] _lefts = [0];

    /// <summary>Creates a layout.</summary>
    /// <param name="rowHeight">Height of one body row.</param>
    /// <param name="headerHeight">Height of the fixed header row.</param>
    public GridLayout(double rowHeight, double headerHeight)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rowHeight);
        ArgumentOutOfRangeException.ThrowIfNegative(headerHeight);
        RowHeight = rowHeight;
        HeaderHeight = headerHeight;
    }

    /// <summary>Gets the height of one body row.</summary>
    public double RowHeight { get; }

    /// <summary>Gets the height of the fixed header row.</summary>
    public double HeaderHeight { get; }

    /// <summary>Gets the number of columns.</summary>
    public int ColumnCount => _lefts.Length - 1;

    /// <summary>Gets the sum of all column widths.</summary>
    public double TotalWidth => _lefts[^1];

    /// <summary>Clamps a width to the allowed range.</summary>
    /// <param name="width">The requested width.</param>
    /// <returns>The width within <see cref="MinColumnWidth"/> and <see cref="MaxColumnWidth"/>.</returns>
    public static double ClampWidth(double width) => Math.Clamp(width, MinColumnWidth, MaxColumnWidth);

    /// <summary>Replaces all column widths (each clamped).</summary>
    /// <param name="widths">The new widths, one per column.</param>
    public void SetColumnWidths(IReadOnlyList<double> widths)
    {
        ArgumentNullException.ThrowIfNull(widths);
        var lefts = new double[widths.Count + 1];
        for (var i = 0; i < widths.Count; i++)
        {
            lefts[i + 1] = lefts[i] + ClampWidth(widths[i]);
        }

        _lefts = lefts;
    }

    /// <summary>Gets the width of a column.</summary>
    /// <param name="column">Zero-based column index.</param>
    /// <returns>The width.</returns>
    public double ColumnWidth(int column) => _lefts[column + 1] - _lefts[column];

    /// <summary>Gets the left edge of a column in content coordinates.</summary>
    /// <param name="column">Zero-based column index, or <see cref="ColumnCount"/> for the right edge.</param>
    /// <returns>The left edge.</returns>
    public double ColumnLeft(int column) => _lefts[column];

    /// <summary>Resizes one column (clamped) and shifts the following ones.</summary>
    /// <param name="column">Zero-based column index.</param>
    /// <param name="width">The requested width.</param>
    public void SetColumnWidth(int column, double width)
    {
        var delta = ClampWidth(width) - ColumnWidth(column);
        for (var i = column + 1; i < _lefts.Length; i++)
        {
            _lefts[i] += delta;
        }
    }

    /// <summary>Gets the height of all body rows.</summary>
    /// <param name="rowCount">The number of rows.</param>
    /// <returns>The content height without the header.</returns>
    public double TotalHeight(long rowCount) => rowCount * RowHeight;

    /// <summary>Gets the largest useful vertical scroll offset.</summary>
    /// <param name="rowCount">The number of rows.</param>
    /// <param name="bodyHeight">The visible height below the header.</param>
    /// <returns>The maximum offset, never negative.</returns>
    public double MaxScrollY(long rowCount, double bodyHeight) => Math.Max(0, TotalHeight(rowCount) - bodyHeight);

    /// <summary>Decides whether the column widths must be measured again after the data changed.</summary>
    /// <param name="pending">Whether a measure was already requested and not yet done.</param>
    /// <param name="rowCount">The number of rows loaded so far.</param>
    /// <param name="sampleRows">The number of rows the widths are sampled from.</param>
    /// <param name="userResized">Whether the user chose the widths.</param>
    /// <returns><see langword="true"/> while no widths exist, or while the sample is still filling and the user has not resized.</returns>
    public bool NeedsMeasure(bool pending, long rowCount, int sampleRows, bool userResized) =>
        pending || ColumnCount == 0 || (!userResized && rowCount <= sampleRows);

    /// <summary>Gets the largest useful horizontal scroll offset.</summary>
    /// <param name="viewportWidth">The visible width.</param>
    /// <returns>The maximum offset, never negative.</returns>
    public double MaxScrollX(double viewportWidth) => Math.Max(0, TotalWidth - viewportWidth);

    /// <summary>Gets the rows that intersect the body viewport.</summary>
    /// <param name="scrollY">The vertical scroll offset.</param>
    /// <param name="bodyHeight">The visible height below the header.</param>
    /// <param name="rowCount">The number of rows.</param>
    /// <returns>The first visible row and the row after the last visible one (empty when equal).</returns>
    public (long First, long End) VisibleRows(double scrollY, double bodyHeight, long rowCount)
    {
        if (rowCount <= 0 || bodyHeight <= 0)
        {
            return (0, 0);
        }

        var first = Math.Clamp((long)Math.Floor(scrollY / RowHeight), 0, rowCount);
        var end = Math.Clamp((long)Math.Ceiling((scrollY + bodyHeight) / RowHeight), first, rowCount);
        return (first, end);
    }

    /// <summary>Gets the columns that intersect the viewport.</summary>
    /// <param name="scrollX">The horizontal scroll offset.</param>
    /// <param name="viewportWidth">The visible width.</param>
    /// <returns>The first visible column and the column after the last visible one (empty when equal).</returns>
    public (int First, int End) VisibleColumns(double scrollX, double viewportWidth)
    {
        if (ColumnCount == 0 || viewportWidth <= 0 || scrollX >= TotalWidth)
        {
            return (0, 0);
        }

        var first = ColumnAt(Math.Max(0, scrollX));
        var right = scrollX + viewportWidth;
        var end = first;
        while (end < ColumnCount && _lefts[end] < right)
        {
            end++;
        }

        return (first, end);
    }

    /// <summary>Finds the column containing a content x coordinate.</summary>
    /// <param name="contentX">The x coordinate relative to the content origin.</param>
    /// <returns>The column index, or -1 outside the columns.</returns>
    public int ColumnAt(double contentX)
    {
        if (contentX < 0 || contentX >= TotalWidth)
        {
            return -1;
        }

        var index = Array.BinarySearch(_lefts, 0, ColumnCount, contentX);
        return index >= 0 ? index : ~index - 1;
    }

    /// <summary>Finds the column whose right border lies within <paramref name="tolerance"/> of a viewport x coordinate.</summary>
    /// <param name="viewX">The x coordinate relative to the control.</param>
    /// <param name="scrollX">The horizontal scroll offset.</param>
    /// <param name="tolerance">The half-width of the grab zone.</param>
    /// <returns>The column to resize, or -1 when no border is close.</returns>
    public int ResizeHandleAt(double viewX, double scrollX, double tolerance)
    {
        var contentX = viewX + scrollX;
        var column = ColumnAt(contentX);
        if (column < 0)
        {
            return -1;
        }

        if (_lefts[column + 1] - contentX <= tolerance)
        {
            return column;
        }

        return column > 0 && contentX - _lefts[column] <= tolerance ? column - 1 : -1;
    }

    /// <summary>Finds the column under a header point and the button under it; the resize handle wins over the buttons.</summary>
    /// <param name="x">The point's x, in canvas coordinates.</param>
    /// <param name="gutterWidth">The width of the row-number column.</param>
    /// <param name="scrollX">The horizontal scroll offset.</param>
    /// <param name="resizeTolerance">How far from a column edge the resize handle reaches.</param>
    /// <param name="buttonsZone">The width of the sort and filter buttons together, at the right of a header.</param>
    /// <param name="buttonWidth">The width of the filter button.</param>
    /// <returns>The column (-1 for none) and the button (0 none, 1 sort, 2 filter).</returns>
    public (int Column, int Button) HeaderHit(double x, double gutterWidth, double scrollX, double resizeTolerance, double buttonsZone, double buttonWidth)
    {
        if (x < gutterWidth || ResizeHandleAt(x - gutterWidth, scrollX, resizeTolerance) >= 0)
        {
            return (-1, 0);
        }

        var column = ColumnAt(x - gutterWidth + scrollX);
        if (column < 0)
        {
            return (-1, 0);
        }

        var right = gutterWidth + ColumnLeft(column) + ColumnWidth(column) - scrollX;
        var from = right - buttonsZone;
        return (column, x < from ? 0 : x < from + buttonWidth ? 2 : 1);
    }

    /// <summary>Finds the body cell nearest a point; a point outside the columns snaps to the first or last one.</summary>
    /// <param name="x">The point's x, in canvas coordinates.</param>
    /// <param name="y">The point's y, in canvas coordinates.</param>
    /// <param name="gutterWidth">The width of the row-number column.</param>
    /// <param name="scrollX">The horizontal scroll offset.</param>
    /// <param name="scrollY">The vertical scroll offset.</param>
    /// <param name="rowCount">The number of rows; must be positive.</param>
    /// <param name="columnCount">The number of columns of the data; must be positive.</param>
    /// <returns>The row and the column.</returns>
    public (long Row, int Column) NearestCell(double x, double y, double gutterWidth, double scrollX, double scrollY, long rowCount, int columnCount)
    {
        var column = ColumnAt(x - gutterWidth + scrollX);
        if (column < 0)
        {
            column = x - gutterWidth + scrollX < 0 ? 0 : columnCount - 1;
        }

        return (Math.Clamp((long)((y - HeaderHeight + scrollY) / RowHeight), 0, rowCount - 1), column);
    }

    /// <summary>Captures the scroll offsets and, when the user resized a column, the column widths.</summary>
    /// <param name="scrollX">The horizontal scroll offset.</param>
    /// <param name="scrollY">The vertical scroll offset.</param>
    /// <param name="userResized">Whether the user chose the widths.</param>
    /// <returns>The memo to put back after a refresh.</returns>
    public GridViewMemo Capture(double scrollX, double scrollY, bool userResized)
    {
        double[]? widths = null;
        if (userResized)
        {
            widths = new double[ColumnCount];
            for (var i = 0; i < widths.Length; i++)
            {
                widths[i] = ColumnWidth(i);
            }
        }

        return new GridViewMemo(scrollX, scrollY, widths, ColumnCount);
    }
}
