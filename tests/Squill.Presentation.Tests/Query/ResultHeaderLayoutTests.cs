using Squill.Presentation.Query;
using Xunit;

namespace Squill.Presentation.Tests.Query;

public sealed class ResultHeaderLayoutTests
{
    private static readonly EditRowWidths EditEn = new(80, 150, 10, 300, 100, 30, 150);

    private static ResultHeaderWidths En(EditRowWidths? edit = null) => new(100, 120, 60, 150, 30, 80, 30, 30, edit);

    [Theory]
    [InlineData(530, ResultHeaderLevel.Full)]
    [InlineData(529, ResultHeaderLevel.CompactViewTools)]
    [InlineData(360, ResultHeaderLevel.CompactViewTools)]
    [InlineData(359, ResultHeaderLevel.CompactViewToggle)]
    [InlineData(300, ResultHeaderLevel.CompactViewToggle)]
    [InlineData(299, ResultHeaderLevel.Overflow)]
    [InlineData(10, ResultHeaderLevel.Overflow)]
    public void Choose_WithoutEditRow_FollowsTheViewRowOnly(double available, ResultHeaderLevel expected) =>
        Assert.Equal(expected, ResultHeaderLayout.Choose(available, En()));

    [Theory]
    [InlineData(782, ResultHeaderLevel.Full)]
    [InlineData(781, ResultHeaderLevel.NoSecondaryText)]
    [InlineData(529, ResultHeaderLevel.CompactViewTools)]
    [InlineData(458, ResultHeaderLevel.CompactViewTools)]
    [InlineData(457, ResultHeaderLevel.CompactEditButtons)]
    [InlineData(360, ResultHeaderLevel.CompactEditButtons)]
    [InlineData(359, ResultHeaderLevel.CompactViewToggle)]
    [InlineData(300, ResultHeaderLevel.CompactViewToggle)]
    [InlineData(299, ResultHeaderLevel.Overflow)]
    public void Choose_WithEditRow_BothRowsMustFit(double available, ResultHeaderLevel expected) =>
        Assert.Equal(expected, ResultHeaderLayout.Choose(available, En(EditEn)));

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(double.NaN)]
    public void Choose_NotLaidOutYet_IsFull(double available) =>
        Assert.Equal(ResultHeaderLevel.Full, ResultHeaderLayout.Choose(available, En(EditEn)));

    [Fact]
    public void Choose_IsMonotonic()
    {
        var previous = ResultHeaderLevel.Overflow;
        for (double w = 1; w <= 900; w++)
        {
            var level = ResultHeaderLayout.Choose(w, En(EditEn));
            Assert.True(level <= previous, $"width {w}");
            previous = level;
        }
    }

    [Fact]
    public void Choose_LongerFrenchWidths_CollapseEarlier()
    {
        var french = new ResultHeaderWidths(100, 140, 60, 190, 30, 100, 30, 30, new EditRowWidths(90, 180, 10, 380, 100, 30, 200));
        Assert.True(ResultHeaderLayout.Choose(500, french) > ResultHeaderLayout.Choose(500, En(EditEn)));
    }

    [Theory]
    [InlineData(ResultHeaderLevel.Full, 530)]
    [InlineData(ResultHeaderLevel.NoSecondaryText, 530)]
    [InlineData(ResultHeaderLevel.CompactViewTools, 360)]
    [InlineData(ResultHeaderLevel.CompactEditButtons, 360)]
    [InlineData(ResultHeaderLevel.CompactViewToggle, 300)]
    [InlineData(ResultHeaderLevel.Overflow, 300)]
    public void ViewRowWidth_SumsVisibleGroupsAndGaps(ResultHeaderLevel level, double expected) =>
        Assert.Equal(expected, ResultHeaderLayout.ViewRowWidth(En(), level));

    [Theory]
    [InlineData(ResultHeaderLevel.Full, 782)]
    [InlineData(ResultHeaderLevel.NoSecondaryText, 458)]
    [InlineData(ResultHeaderLevel.CompactViewTools, 458)]
    [InlineData(ResultHeaderLevel.CompactEditButtons, 258)]
    [InlineData(ResultHeaderLevel.CompactViewToggle, 258)]
    [InlineData(ResultHeaderLevel.Overflow, 230)]
    public void EditRowWidth_SumsVisibleGroupsAndGaps(ResultHeaderLevel level, double expected) =>
        Assert.Equal(expected, ResultHeaderLayout.EditRowWidth(EditEn, level, 30));
}
