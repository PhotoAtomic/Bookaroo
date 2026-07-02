using Bookaroo.Core.Rendering;

namespace Bookaroo.Core.Tests;

public class PdfRendererTests
{
    [Fact]
    public void Render_ProducesValidPdf()
    {
        var output = Path.Combine(Path.GetTempPath(), $"bookaroo-test-{Guid.NewGuid():N}.pdf");
        try
        {
            PdfRenderer.Render(Fixtures.Paper(), Fixtures.Sources(), "it", output);

            var bytes = File.ReadAllBytes(output);
            Assert.True(bytes.Length > 1000);
            Assert.Equal("%PDF"u8.ToArray(), bytes[..4]);
        }
        finally
        {
            File.Delete(output);
        }
    }

    [Fact]
    public void CitationFormatter_FormatsAuthorsAndYear()
    {
        var s = Fixtures.Sources();
        Assert.StartsWith("A. Rossi et al. (2021). Quantum entanglement: a review. arXiv,", s[0].FormattedCitation);
        Assert.StartsWith("Entanglement quantistico. Wikipedia,", s[1].FormattedCitation);
        Assert.Contains("consultato il 2026-07-03", s[2].FormattedCitation);
    }
}
