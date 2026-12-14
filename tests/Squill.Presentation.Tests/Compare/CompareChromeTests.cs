using Squill.Core;
using Squill.Core.Data.Compare;
using Squill.Core.Schema.Compare;
using Squill.Presentation.Compare;
using Squill.Presentation.Localization;
using Xunit;

namespace Squill.Presentation.Tests.Compare;

public sealed class CompareChromeTests
{
    [Fact]
    public void ExecuteLabel_NamesTheProductionTargetOnly()
    {
        Assert.Equal(UiText.Get("compare.running"), CompareChrome.ExecuteLabel(true, ConnectionEnvironment.Production));
        Assert.Equal(UiText.Get("compare.execute"), CompareChrome.ExecuteLabel(false, ConnectionEnvironment.Development));
        Assert.Equal(UiText.Format("compare.executeIn", UiText.Get("status.production")), CompareChrome.ExecuteLabel(false, ConnectionEnvironment.Production));
    }

    [Fact]
    public void IndexOfAndAt_RoundTripAndStayInRange()
    {
        string[] items = ["a", "b"];
        Assert.Equal(1, CompareChrome.IndexOf(items, "b"));
        Assert.Equal(-1, CompareChrome.IndexOf(items, null));
        Assert.Equal(-1, CompareChrome.IndexOf(items, "z"));
        Assert.Equal("a", CompareChrome.At(items, 0));
        Assert.Null(CompareChrome.At(items, -1));
        Assert.Null(CompareChrome.At(items, 2));
    }

    [Fact]
    public void KindBrushes_ColorAddedRemovedAndChanged()
    {
        Assert.Equal(("SquillCellAddedBrush", "SquillSuccessBrush"), CompareChrome.SchemaKindBrushes(DifferenceKind.Added));
        Assert.Equal(("SquillCellDeletedBrush", "SquillDangerBrush"), CompareChrome.SchemaKindBrushes(DifferenceKind.Removed));
        Assert.Equal("SquillAccentTextBrush", CompareChrome.SchemaKindBrushes(DifferenceKind.Modified).Fore);
        Assert.Equal("+", CompareChrome.DataKindStyle(RowDifferenceKind.OnlyInSource).Glyph);
        Assert.Equal("-", CompareChrome.DataKindStyle(RowDifferenceKind.OnlyInTarget).Glyph);
        Assert.Equal("~", CompareChrome.DataKindStyle(RowDifferenceKind.Changed).Glyph);
    }
}
