using Squill.Presentation.Query;
using Xunit;

namespace Squill.Presentation.Tests.Query;

public sealed class ParameterValueTests
{
    [Fact]
    public void Bound_IsNullWhenNull_EvenWithValue() => Assert.Null(new ParameterValue("p", "1", true, 1L).Bound);

    [Fact]
    public void Bound_ReturnsTheTypedValue() => Assert.Equal(1L, new ParameterValue("p", "1", false, 1L).Bound);

    [Fact]
    public void Bound_FallsBackToText() => Assert.Equal("1", new ParameterValue("p", "1", false).Bound);
}
