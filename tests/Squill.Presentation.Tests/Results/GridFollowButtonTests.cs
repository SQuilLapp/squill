using Squill.Presentation.Results;
using Xunit;

namespace Squill.Presentation.Tests.Results;

public sealed class GridFollowButtonTests
{
    private const double Gutter = 36;

    private static GridLayout Layout()
    {
        var layout = new GridLayout(24, 30);
        layout.SetColumnWidths([100, 100, 100]);
        return layout;
    }

    [Fact]
    public void Box_AtScrollZero_SitsAtTheRightEdgeOfTheCell()
    {
        var box = GridFollowButton.Box(Layout(), 2, 1, 0, 0, 300, 200, Gutter);

        Assert.Equal(new GridFollowButton.ButtonBox(Gutter + 200 - 20, 30 + 48, 20, 24), box);
    }

    [Fact]
    public void Box_Scrolled_ShiftsBothAxes()
    {
        var box = GridFollowButton.Box(Layout(), 5, 0, 40, 100, 300, 200, Gutter);

        Assert.Equal(new GridFollowButton.ButtonBox(Gutter + 100 - 40 - 20, 30 + 120 - 100, 20, 24), box);
    }

    [Fact]
    public void Box_ScrolledOutOnEachSide_IsNull()
    {
        var layout = Layout();

        Assert.Null(GridFollowButton.Box(layout, 0, 0, 100, 0, 300, 200, Gutter));
        Assert.Null(GridFollowButton.Box(layout, 0, 2, 0, 0, 100, 200, Gutter));
        Assert.Null(GridFollowButton.Box(layout, 0, 0, 0, 24, 300, 200, Gutter));
        Assert.Null(GridFollowButton.Box(layout, 9, 0, 0, 0, 300, 200, Gutter));
        Assert.Null(GridFollowButton.Box(layout, 0, 3, 0, 0, 300, 200, Gutter));
        Assert.Null(GridFollowButton.Box(layout, 0, -1, 0, 0, 300, 200, Gutter));
    }

    [Fact]
    public void Contains_IsHalfOpen()
    {
        var box = new GridFollowButton.ButtonBox(10, 20, 20, 24);

        Assert.True(box.Contains(10, 20));
        Assert.True(box.Contains(29.9, 43.9));
        Assert.False(box.Contains(30, 30));
        Assert.False(box.Contains(20, 44));
        Assert.False(box.Contains(9.9, 30));
        Assert.False(box.Contains(20, 19.9));
    }

    [Fact]
    public void CellAt_FindsBodyCellsOnly()
    {
        var layout = Layout();

        Assert.Null(GridFollowButton.CellAt(layout, 50, 10, 0, 0, 10, Gutter));
        Assert.Null(GridFollowButton.CellAt(layout, 10, 50, 0, 0, 10, Gutter));
        Assert.Null(GridFollowButton.CellAt(layout, 50, 30 + 24 * 10, 0, 0, 10, Gutter));
        Assert.Null(GridFollowButton.CellAt(layout, Gutter + 300, 50, 0, 0, 10, Gutter));
        Assert.Equal((0L, 0), GridFollowButton.CellAt(layout, Gutter, 30, 0, 0, 10, Gutter));
        Assert.Equal((4L, 2), GridFollowButton.CellAt(layout, Gutter + 230, 30 + 90, 20, 10, 10, Gutter));
    }

    [Fact]
    public void TextRoom_LeavesTheButtonZone()
    {
        Assert.Equal(84, GridFollowButton.TextRoom(100, 8, false));
        Assert.Equal(64, GridFollowButton.TextRoom(100, 8, true));
    }
}
