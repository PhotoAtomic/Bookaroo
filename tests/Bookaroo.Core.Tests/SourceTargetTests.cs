using Bookaroo.Core.Pipeline;

namespace Bookaroo.Core.Tests;

public class SourceTargetTests
{
    [Theory]
    [InlineData(0, false, 6, 6)]    // 0 = provider default
    [InlineData(0, true, 4, 4)]
    [InlineData(10, false, 6, 10)]  // explicit request wins
    [InlineData(1, false, 6, 2)]    // clamped low
    [InlineData(50, false, 6, 12)]  // clamped high
    [InlineData(10, true, 4, 6)]    // lite providers capped at 6
    public void EffectiveSourceTarget_ClampsAndCaps(int requested, bool isLite, int providerDefault, int expected)
        => Assert.Equal(expected, PaperGenerator.EffectiveSourceTarget(requested, isLite, providerDefault));
}
