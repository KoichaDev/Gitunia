using Gitunia.Core.DiffPane;
using Xunit;

namespace Gitunia.Core.Tests.DiffPane;

[Trait("Os", "Independent")]
public class DiffLayoutCycleTests
{
    [Theory]
    [InlineData(false, false, true, false)]
    [InlineData(true, false, true, true)]
    [InlineData(true, true, false, false)]
    [InlineData(false, true, true, true)]
    public void GivenALayout_WhenCycling_ThenTheNextStepFollows(bool isSplit, bool isZoomed, bool nextSplit, bool nextZoomed)
    {
        var next = DiffLayoutCycle.Next(new DiffLayout(isSplit, isZoomed));

        Assert.Equal(new DiffLayout(nextSplit, nextZoomed), next);
    }
}
