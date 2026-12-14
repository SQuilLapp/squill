using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Squill.App.Avalonia.Controls;
using Squill.Core;
using Squill.Presentation.Results;
using Xunit;

namespace Squill.App.Avalonia.Tests;

[Collection("Headless")]
public sealed class GridFollowButtonUiTests
{
    private sealed class Source : IGridDataSource
    {
        public event EventHandler? Changed
        {
            add { }
            remove { }
        }

        public IReadOnlyList<ColumnInfo> Columns { get; } = [new("id", "int", typeof(int), false, 0), new("client_id", "int", typeof(int), false, 1)];
        public long RowCount => 40;
        public bool IsComplete => true;
        public bool IsTruncated => false;
        public object? GetCell(long row, int column) => row;
    }

    private static (Window Window, DataGridView View, List<CellRequestedEventArgs> Requests) Show()
    {
        var view = new DataGridView { DataSource = new Source() };
        var window = new Window { Width = 400, Height = 300, Content = view };
        window.Show();
        var requests = new List<CellRequestedEventArgs>();
        view.Canvas.FollowCellRequested += (_, e) => requests.Add(e);
        view.Canvas.FollowColumns = new HashSet<int> { 1 };
        view.Canvas.CanFollowCell = (r, _) => r != 2;
        view.Canvas.FollowTip = (r, _) => "tip " + r;
        return (window, view, requests);
    }

    // A point inside the button box of a cell, in window coordinates; dx moves it left of the box right edge.
    private static Point Inside(DataGridView view, Window window, long row, int column, double dx = 10)
    {
        var rect = view.Canvas.CellRect(row, column)!.Value;
        return view.Canvas.TranslatePoint(new Point(rect.Right - dx, rect.Top + (rect.Height / 2)), window)!.Value;
    }

    [Fact]
    public Task Press_in_the_button_box_requests_the_jump_selects_the_cell_and_leaves_no_capture() => Headless.Session.Dispatch(() =>
    {
        var (window, view, requests) = Show();
        window.MouseDown(Inside(view, window, 0, 1), MouseButton.Left);
        window.MouseUp(Inside(view, window, 0, 1), MouseButton.Left);
        var request = Assert.Single(requests);
        Assert.Equal((0L, 1), (request.Row, request.Column));
        var rect = view.Canvas.CellRect(0, 1)!.Value;
        Assert.Equal(rect.Right - GridFollowButton.Width, request.Anchor.X, 3);
        Assert.Equal(rect.Bottom, request.Anchor.Y, 3);
        Assert.Equal((0L, 1), (view.Canvas.Selection.ActiveRow, view.Canvas.Selection.ActiveColumn));
        window.MouseMove(Inside(view, window, 3, 0));
        Assert.Equal(0L, view.Canvas.Selection.ActiveRow);
        window.Close();
    }, TestContext.Current.CancellationToken);

    [Fact]
    public Task Text_part_row_without_key_and_other_column_raise_nothing() => Headless.Session.Dispatch(() =>
    {
        var (window, view, requests) = Show();
        window.MouseDown(Inside(view, window, 0, 1, GridFollowButton.Width + 30), MouseButton.Left);
        window.MouseUp(Inside(view, window, 0, 1, GridFollowButton.Width + 30), MouseButton.Left);
        Assert.Equal((0L, 1), (view.Canvas.Selection.ActiveRow, view.Canvas.Selection.ActiveColumn));
        window.MouseDown(Inside(view, window, 2, 1), MouseButton.Left);
        window.MouseUp(Inside(view, window, 2, 1), MouseButton.Left);
        Assert.Equal(2L, view.Canvas.Selection.ActiveRow);
        window.MouseDown(Inside(view, window, 0, 0), MouseButton.Left);
        window.MouseUp(Inside(view, window, 0, 0), MouseButton.Left);
        Assert.Empty(requests);
        window.Close();
    }, TestContext.Current.CancellationToken);

    [Fact]
    public Task The_box_moves_with_the_cell_when_the_grid_scrolls() => Headless.Session.Dispatch(() =>
    {
        var (window, view, requests) = Show();
        var before = Inside(view, window, 5, 1);
        view.Canvas.ScrollY = 26 * 3;
        window.MouseDown(before, MouseButton.Left);
        window.MouseUp(before, MouseButton.Left);
        Assert.Equal(8L, Assert.Single(requests).Row); // the old place now shows row 8, not row 5
        var after = Inside(view, window, 5, 1);
        window.MouseDown(after, MouseButton.Left);
        window.MouseUp(after, MouseButton.Left);
        Assert.Equal(new long[] { 8, 5 }, requests.Select(r => r.Row));
        window.Close();
    }, TestContext.Current.CancellationToken);

    [Fact]
    public Task Pointer_over_the_button_sets_the_tooltip_and_leaving_clears_it() => Headless.Session.Dispatch(() =>
    {
        var (window, view, _) = Show();
        window.MouseMove(Inside(view, window, 0, 1));
        Assert.Equal("tip 0", ToolTip.GetTip(view.Canvas));
        window.MouseMove(Inside(view, window, 0, 0));
        Assert.Null(ToolTip.GetTip(view.Canvas));
        window.Close();
    }, TestContext.Current.CancellationToken);
}
