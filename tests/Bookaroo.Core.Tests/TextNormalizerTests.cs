using Bookaroo.Core.Models;
using Bookaroo.Core.Rendering;

namespace Bookaroo.Core.Tests;

public class TextNormalizerTests
{
    // Input uses "\\u00f9" = a literal backslash-u escape (what the model wrongly emits);
    // expected uses "ù" = the real accented character.
    [Theory]
    [InlineData("potrebbero svolgere pi\\u00f9 lavori", "potrebbero svolgere più lavori")]
    [InlineData("cos\\u00ec e perch\\u00e9", "così e perché")]
    [InlineData("citt\\u00e0 gi\\u00e0", "città già")]
    [InlineData("caff\\u00E8", "caffè")] // uppercase hex too
    [InlineData("testo normale senza escape", "testo normale senza escape")]
    [InlineData("già accentato correttamente", "già accentato correttamente")] // already decoded stays put
    public void Decode_RepairsResidualUnicodeEscapes(string input, string expected)
        => Assert.Equal(expected, TextNormalizer.Decode(input));

    [Fact]
    public void Normalize_DecodesEveryTextField()
    {
        var paper = new PaperDocument
        {
            Title = "La computazione pi\\u00f9 efficiente",
            Abstract = "Un riassunto con perch\\u00e9 e cos\\u00ec.",
            Sections =
            [
                new PaperSection { Heading = "Sezione \\u00e0", Content = "Contenuto con gi\\u00e0 [1]." },
            ],
            Conclusions = "In conclusione, pi\\u00f9 fonti [2].",
            CitedSources = [1, 2],
        };

        var result = TextNormalizer.Normalize(paper);

        Assert.Equal("La computazione più efficiente", result.Title);
        Assert.Equal("Un riassunto con perché e così.", result.Abstract);
        Assert.Equal("Sezione à", result.Sections[0].Heading);
        Assert.Equal("Contenuto con già [1].", result.Sections[0].Content);
        Assert.Equal("In conclusione, più fonti [2].", result.Conclusions);
        Assert.Equal([1, 2], result.CitedSources); // non-text fields untouched
    }
}
