using Squill.Presentation.TestData;
using Xunit;

namespace Squill.Presentation.Tests.TestData;

public sealed class SeededRandomTests
{
    [Fact]
    public void SameSeed_givesTheSameSequence_andValuesStayInRange()
    {
        var a = new SeededRandom(42);
        var b = new SeededRandom(42);
        for (var i = 0; i < 1000; i++)
        {
            var n = a.Next(10, 20);
            Assert.Equal(n, b.Next(10, 20));
            Assert.InRange(n, 10, 19);
            Assert.InRange(a.NextDouble(), 0.0, 0.999999);
            b.NextDouble();
        }

        Assert.NotEqual(new SeededRandom(1).NextInt64(1L << 40), new SeededRandom(2).NextInt64(1L << 40));
    }
}
