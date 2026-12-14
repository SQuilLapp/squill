namespace Squill.Presentation.Results;

/// <summary>The scroll offsets and chosen column widths of a grid, kept across a refresh.</summary>
/// <param name="ScrollX">The horizontal scroll offset.</param>
/// <param name="ScrollY">The vertical scroll offset.</param>
/// <param name="Widths">The widths of the columns when the user resized one, else <see langword="null"/>.</param>
/// <param name="ColumnCount">The number of columns the memo was taken with.</param>
public readonly record struct GridViewMemo(double ScrollX, double ScrollY, double[]? Widths, int ColumnCount);
