using Bookaroo.Core.Text;

namespace Bookaroo.Core.Tests;

public class ExcerptExtractorTests
{
    [Fact]
    public void Truncate_ShortTextIsUntouched()
    {
        Assert.Equal("breve testo", ExcerptExtractor.Truncate("breve testo", 100));
    }

    [Fact]
    public void Truncate_KeepsHeadAndTailWithMarker()
    {
        var paragraphs = Enumerable.Range(1, 50).Select(i => $"Paragrafo numero {i} con del contenuto utile.");
        var text = string.Join("\n\n", paragraphs);

        var result = ExcerptExtractor.Truncate(text, 500);

        Assert.True(result.Length <= 520, $"length {result.Length}");
        Assert.Contains("[...]", result);
        Assert.StartsWith("Paragrafo numero 1", result);
        Assert.Contains("numero 50", result);
    }
}
