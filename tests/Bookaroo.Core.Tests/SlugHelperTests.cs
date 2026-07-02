using Bookaroo.Core.Slugs;

namespace Bookaroo.Core.Tests;

public class SlugHelperTests
{
    [Theory]
    [InlineData("L'entanglement quantistico", "l-entanglement-quantistico")]
    [InlineData("La fotosintesi: come funziona?", "la-fotosintesi-come-funziona")]
    [InlineData("Città però già", "citta-pero-gia")]
    [InlineData("  ---  ", "paper")]
    [InlineData("CON", "x-con")]
    [InlineData("nul", "x-nul")]
    public void Slugify_ProducesWindowsSafeSlugs(string input, string expected)
        => Assert.Equal(expected, SlugHelper.Slugify(input));

    [Fact]
    public void Slugify_CapsLengthAtWordBoundary()
    {
        var slug = SlugHelper.Slugify(string.Join(' ', Enumerable.Repeat("parola", 30)), maxLength: 20);
        Assert.True(slug.Length <= 20);
        Assert.False(slug.EndsWith('-'));
    }

    [Fact]
    public void Unique_AppendsCounterOnCollision()
    {
        var existing = new HashSet<string> { "topic", "topic-2" };
        Assert.Equal("topic-3", SlugHelper.Unique("topic", existing.Contains));
        Assert.Equal("altro", SlugHelper.Unique("altro", existing.Contains));
    }
}
