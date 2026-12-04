namespace Squill.Presentation.Results;

/// <summary>Geometry of the foreign key button drawn at the right edge of a grid cell; both heads draw and hit-test with it.</summary>
public static class GridFollowButton
{
    /// <summary>The zone reserved at the right edge of a cell that has the button.</summary>
    public const double Width = 20;

    /// <summary>The size of the arrow glyph.</summary>
    public const double GlyphSize = 12;

    /// <summary>The size of the hover pill behind the glyph.</summary>
    public const double PillSize = 16;

    /// <summary>A rectangle in surface coordinates.</summary>
    /// <param name="X">Left edge.</param>
    /// <param name="Y">Top edge.</param>
    /// <param name="Width">Width.</param>
    /// <param name="Height">Height.</param>
    public readonly record struct ButtonBox(double X, double Y, double Width, double Height)
    {
        /// <summary>Tells whether a point is inside: left and top edges inclusive, right and bottom exclusive.</summary>
        /// <param name="x">The x coordinate.</param>
        /// <param name="y">The y coordinate.</param>
        /// <returns><see langword="true"/> when the point is inside.</returns>
        public bool Contains(double x, double y) => x >= X && x < X + Width && y >= Y && y < Y + Height;
    }

    /// <summary>Gets the button zone of a cell in surface coordinates.</summary>
    /// <param name="layout">The grid layout.</param>
    /// <param name="row">The row index.</param>
    /// <param name="column">The column index.</param>
    /// <param name="scrollX">The horizontal scroll offset.</param>
    /// <param name="scrollY">The vertical scroll offset.</param>
    /// <param name="viewportWidth">The visible width right of the gutter.</param>
    /// <param name="bodyHeight">The visible height below the header.</param>
    /// <param name="gutter">The width of the row gutter.</param>
    /// <returns>The zone, or <see langword="null"/> when it is outside the data viewport or the column does not exist.</returns>
    public static ButtonBox? Box(GridLayout layout, long row, int column, double scrollX, double scrollY, double viewportWidth, double bodyHeight, double gutter)
    {
        ArgumentNullException.ThrowIfNull(layout);
        if (column < 0 || column >= layout.ColumnCount)
            return null;
        var x = gutter + layout.ColumnLeft(column) + layout.ColumnWidth(column) - scrollX - Width;
        var y = layout.HeaderHeight + row * layout.RowHeight - scrollY;
        if (x + Width <= gutter || x >= gutter + viewportWidth
            || y + layout.RowHeight <= layout.HeaderHeight || y >= layout.HeaderHeight + bodyHeight)
            return null;
        return new ButtonBox(x, y, Width, layout.RowHeight);
    }

    /// <summary>Finds the body cell under a surface point, without clamping.</summary>
    /// <param name="layout">The grid layout.</param>
    /// <param name="x">The x coordinate.</param>
    /// <param name="y">The y coordinate.</param>
    /// <param name="scrollX">The horizontal scroll offset.</param>
    /// <param name="scrollY">The vertical scroll offset.</param>
    /// <param name="rowCount">The number of rows.</param>
    /// <param name="gutter">The width of the row gutter.</param>
    /// <returns>The cell, or <see langword="null"/> in the header, the gutter, past the last row or past the last column.</returns>
    public static (long Row, int Column)? CellAt(GridLayout layout, double x, double y, double scrollX, double scrollY, long rowCount, double gutter)
    {
        ArgumentNullException.ThrowIfNull(layout);
        if (x < gutter || y < layout.HeaderHeight)
            return null;
        var column = layout.ColumnAt(x - gutter + scrollX);
        var row = (long)Math.Floor((y - layout.HeaderHeight + scrollY) / layout.RowHeight);
        return column < 0 || row >= rowCount ? null : (row, column);
    }

    /// <summary>Gets the width the cell text may use.</summary>
    /// <param name="columnWidth">The column width.</param>
    /// <param name="cellPadding">The padding on each side.</param>
    /// <param name="hasButton">Whether the cell has the button.</param>
    /// <returns>The width left for the text.</returns>
    public static double TextRoom(double columnWidth, double cellPadding, bool hasButton) =>
        columnWidth - 2 * cellPadding - (hasButton ? Width : 0);
}
