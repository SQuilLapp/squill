namespace Squill.Presentation.Results;

/// <summary>Data of a request for the menu or sort of a grid column; each head fixes the point type of its UI framework.</summary>
/// <typeparam name="TPoint">The head's point type.</typeparam>
/// <param name="column">The column concerned, or -1 for the body.</param>
/// <param name="anchor">Where the menu hangs, in canvas coordinates.</param>
public abstract class ColumnRequestEventArgs<TPoint>(int column, TPoint anchor) : EventArgs
{
    /// <summary>Gets the column whose menu is requested.</summary>
    public int Column { get; } = column;

    /// <summary>Gets where the menu hangs, in canvas coordinates.</summary>
    public TPoint Anchor { get; } = anchor;
}

/// <summary>Data of a request to follow a cell; each head fixes the point type of its UI framework.</summary>
/// <typeparam name="TPoint">The head's point type.</typeparam>
/// <param name="row">The row of the cell.</param>
/// <param name="column">The column of the cell.</param>
/// <param name="anchor">Where a choice menu hangs, in canvas coordinates.</param>
public abstract class CellRequestEventArgs<TPoint>(long row, int column, TPoint anchor) : EventArgs
{
    /// <summary>Gets the row of the cell.</summary>
    public long Row { get; } = row;

    /// <summary>Gets the column of the cell.</summary>
    public int Column { get; } = column;

    /// <summary>Gets where a choice menu hangs, in canvas coordinates.</summary>
    public TPoint Anchor { get; } = anchor;
}
