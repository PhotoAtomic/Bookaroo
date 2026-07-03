using Bookaroo.Core.Localization;
using Bookaroo.Core.Models;
using Bookaroo.Core.Rendering;
using Bookaroo.Core.Sources;
using RichardSzalay.MockHttp;

namespace Bookaroo.Core.Tests;

public static class Fixtures
{
    public static PoliteHttpClient Polite(this MockHttpMessageHandler mock) => new(mock.ToHttpClient());

    public static PaperDocument Paper() => new()
    {
        Title = "L'entanglement quantistico: una panoramica",
        Abstract = "Questo articolo presenta una panoramica introduttiva dell'entanglement quantistico, " +
                   "delle sue basi teoriche e delle principali applicazioni sperimentali.",
        Sections =
        [
            new PaperSection
            {
                Heading = "Introduzione",
                Content = "L'entanglement è un fenomeno fondamentale della meccanica quantistica [1].\n\n" +
                          "Fu descritto per la prima volta nel celebre articolo EPR [2] e approfondito da Bell [1][3].",
            },
            new PaperSection
            {
                Heading = "Applicazioni",
                Content = "Le applicazioni spaziano dalla crittografia quantistica al teletrasporto [2]. " +
                          "Un riferimento inesistente [9] deve essere scartato dal renderer.",
            },
        ],
        Conclusions = "L'entanglement resta un campo di ricerca attivo [3].",
        CitedSources = [1, 2, 3],
    };

    public static List<SourceRecord> Sources()
    {
        var accessed = new DateTimeOffset(2026, 7, 3, 10, 0, 0, TimeSpan.Zero);
        var l = L.For("it");
        var candidates = new List<SourceCandidate>
        {
            new()
            {
                Id = "quant-ph/0001", SourceType = SourceType.Arxiv,
                Title = "Quantum entanglement: a review",
                Authors = ["A. Rossi", "B. Bianchi", "C. Verdi"], Year = 2021,
                Url = "https://arxiv.org/abs/quant-ph/0001",
                DownloadUrl = "https://arxiv.org/pdf/quant-ph/0001", Media = MediaType.Pdf,
            },
            new()
            {
                Id = "Entanglement quantistico", SourceType = SourceType.Wikipedia,
                Title = "Entanglement quantistico", Year = null,
                Url = "https://it.wikipedia.org/wiki/Entanglement_quantistico",
                Media = MediaType.Html,
            },
            new()
            {
                Id = "10.1000/bell", SourceType = SourceType.Crossref,
                Title = "On the Einstein Podolsky Rosen paradox",
                Authors = ["J. S. Bell"], Year = 1964,
                Url = "https://doi.org/10.1000/bell",
                Media = MediaType.Html,
            },
        };

        return candidates.Select((c, i) => new SourceRecord
        {
            Index = i + 1,
            Candidate = c,
            LocalFile = $"references/{i + 1:00}-fixture.{(c.Media == MediaType.Pdf ? "pdf" : "html")}",
            AccessedAt = accessed,
            DownloadOk = true,
            FormattedCitation = CitationFormatter.Format(c, accessed, l),
        }).ToList();
    }
}
