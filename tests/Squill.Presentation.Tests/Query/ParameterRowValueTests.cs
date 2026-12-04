using Squill.Presentation.Query;
using Xunit;

namespace Squill.Presentation.Tests.Query;

public sealed class ParameterRowValueTests
{
    private static ParameterValue Value(string text, int hint, bool isNull = false) =>
        new ParameterRowViewModel("p", text, isNull, hint).ToValue();

    [Fact]
    public void Number_BindsLong_ThenDecimal()
    {
        Assert.Equal(2L, Value("2", 1).Bound);
        Assert.Equal(2.5m, Value("2.5", 1).Bound);
        Assert.Equal("2", Value("2", 1).Text);
    }

    [Fact]
    public void Date_BindsDateTime() => Assert.Equal(new DateTime(2024, 3, 5), Value("2024-03-05", 2).Bound);

    [Theory]
    [InlineData("1", true)]
    [InlineData(" TRUE ", true)]
    [InlineData("0", false)]
    [InlineData("false", false)]
    public void Bool_BindsBool(string text, bool expected) => Assert.Equal(expected, Value(text, 3).Bound);

    [Fact]
    public void Text_BindsTheText()
    {
        Assert.Null(Value("2", 0).Value);
        Assert.Equal("2", Value("2", 0).Bound);
    }

    [Fact]
    public void Null_BindsNull() => Assert.Null(Value("2", 1, isNull: true).Bound);

    [Fact]
    public void InvalidInput_FallsBackToText() => Assert.Equal("abc", Value("abc", 1).Bound);

    [Fact]
    public void HintIndex_IsRestoredFromThePreviousValue()
    {
        Assert.Equal(1, ParameterRowViewModel.HintOf(2L));
        Assert.Equal(1, ParameterRowViewModel.HintOf(2.5m));
        Assert.Equal(2, ParameterRowViewModel.HintOf(DateTime.Today));
        Assert.Equal(3, ParameterRowViewModel.HintOf(true));
        Assert.Equal(0, ParameterRowViewModel.HintOf(null));
        Assert.Equal(0, ParameterRowViewModel.HintOf("x"));
    }
}
