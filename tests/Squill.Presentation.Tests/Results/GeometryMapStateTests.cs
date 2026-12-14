using Squill.Presentation.Results;
using Xunit;

namespace Squill.Presentation.Tests.Results;

public sealed class GeometryMapStateTests
{
    [Fact]
    public void Follow_ASwitchedOnMapStaysOnlyForTheSameGeometry()
    {
        var state = new GeometryMapState();
        var attached = new List<GeometryPreviewViewModel?>();
        Assert.False(state.Follow("POINT (1 2)", true, attached.Add));
        state.Toggle(true, attached.Add);
        Assert.True(state.Show);
        Assert.True(state.Follow("POINT (1 2)", true, attached.Add));
        Assert.False(state.Follow("POINT (3 4)", true, attached.Add));
        Assert.False(state.Show);
        Assert.Null(attached[^1]);
    }

    [Fact]
    public void Toggle_OffClearsTheViewerAndHideKeepsNoMap()
    {
        var state = new GeometryMapState();
        var attached = new List<GeometryPreviewViewModel?>();
        state.Toggle(true, attached.Add);
        state.Hide();
        Assert.False(state.Show);
        state.Toggle(false, attached.Add);
        Assert.Equal(2, attached.Count);
        Assert.All(attached, Assert.Null);
    }
}
