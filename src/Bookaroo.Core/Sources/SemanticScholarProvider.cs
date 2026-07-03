using System.Text.Json;
using Bookaroo.Core.Models;

namespace Bookaroo.Core.Sources;

/// <summary>Rate limiting and 429/5xx backoff are handled by <see cref="PoliteHttpClient"/>
/// (semanticscholar.org is spaced at one request per 3s).</summary>
public sealed class SemanticScholarProvider(PoliteHttpClient http, string? apiKey = null) : ISourceProvider
{
    public string Name => "Semantic Scholar";

    public async Task<IReadOnlyList<SourceCandidate>> SearchAsync(string query, string language, int limit, CancellationToken ct)
    {
        var url = "https://api.semanticscholar.org/graph/v1/paper/search" +
                  $"?query={Uri.EscapeDataString(query)}&limit={limit}" +
                  "&fields=title,abstract,authors,year,url,externalIds,openAccessPdf";
        // The key is added per request (the underlying HttpClient is shared across
        // providers, so it must never become a default header).
        var json = await http.GetStringAsync(url, ct, request =>
        {
            if (!string.IsNullOrEmpty(apiKey))
                request.Headers.Add("x-api-key", apiKey);
        });
        using var doc = JsonDocument.Parse(json);

        var results = new List<SourceCandidate>();
        if (!doc.RootElement.TryGetProperty("data", out var data))
            return results;

        foreach (var paper in data.EnumerateArray())
        {
            var title = paper.GetProperty("title").GetString();
            var pageUrl = paper.TryGetProperty("url", out var u) ? u.GetString() : null;
            if (title is null || pageUrl is null)
                continue;

            string? pdfUrl = null;
            if (paper.TryGetProperty("openAccessPdf", out var oa) && oa.ValueKind == JsonValueKind.Object)
                pdfUrl = oa.TryGetProperty("url", out var pu) ? pu.GetString() : null;

            string? doi = null;
            if (paper.TryGetProperty("externalIds", out var ids) && ids.ValueKind == JsonValueKind.Object)
                doi = ids.TryGetProperty("DOI", out var d) && d.ValueKind == JsonValueKind.String ? d.GetString() : null;

            results.Add(new SourceCandidate
            {
                Id = paper.GetProperty("paperId").GetString() ?? title,
                SourceType = SourceType.SemanticScholar,
                Title = title,
                Authors = paper.TryGetProperty("authors", out var authors) && authors.ValueKind == JsonValueKind.Array
                    ? authors.EnumerateArray()
                        .Select(a => a.TryGetProperty("name", out var n) ? n.GetString() : null)
                        .OfType<string>().ToList()
                    : [],
                Year = paper.TryGetProperty("year", out var y) && y.ValueKind == JsonValueKind.Number
                    ? y.GetInt32() : null,
                Url = pageUrl,
                Doi = doi,
                DownloadUrl = pdfUrl,
                Media = pdfUrl is not null ? MediaType.Pdf : MediaType.Html,
                Summary = paper.TryGetProperty("abstract", out var abs) ? abs.GetString() ?? "" : "",
            });
        }
        return results;
    }
}
