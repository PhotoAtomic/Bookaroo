using System.Net;
using System.Text.Json;
using Bookaroo.Core.Models;

namespace Bookaroo.Core.Sources;

public sealed class SemanticScholarProvider(HttpClient http, string? apiKey = null) : ISourceProvider
{
    /// <summary>The API allows ~1 request/second (with key). Requests are serialized and
    /// spaced by at least this interval, whatever concurrency the pipeline uses.</summary>
    private static readonly TimeSpan MinRequestInterval = TimeSpan.FromSeconds(1.5);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private DateTimeOffset _lastRequestAt = DateTimeOffset.MinValue;

    public string Name => "Semantic Scholar";

    public async Task<IReadOnlyList<SourceCandidate>> SearchAsync(string query, string language, int limit, CancellationToken ct)
    {
        var url = "https://api.semanticscholar.org/graph/v1/paper/search" +
                  $"?query={Uri.EscapeDataString(query)}&limit={limit}" +
                  "&fields=title,abstract,authors,year,url,externalIds,openAccessPdf";
        using var doc = JsonDocument.Parse(await GetWithRetryAsync(url, ct));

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

    /// <summary>The anonymous Semantic Scholar pool returns 429 often; back off and retry a few times.</summary>
    private async Task<string> GetWithRetryAsync(string url, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            using var response = await SendThrottledAsync(url, ct);
            if (response.StatusCode != HttpStatusCode.TooManyRequests)
            {
                response.EnsureSuccessStatusCode();
                return await response.Content.ReadAsStringAsync(ct);
            }

            if (attempt >= 3)
                response.EnsureSuccessStatusCode(); // give up -> throws 429, provider is skipped

            var wait = response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(2 * attempt);
            await Task.Delay(wait, ct);
        }
    }

    /// <summary>Serializes requests to the API and enforces <see cref="MinRequestInterval"/> between them.</summary>
    private async Task<HttpResponseMessage> SendThrottledAsync(string url, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var wait = _lastRequestAt + MinRequestInterval - DateTimeOffset.Now;
            if (wait > TimeSpan.Zero)
                await Task.Delay(wait, ct);

            // The HttpClient is shared across providers: the key goes on the single
            // request, never as a default header, so it can't leak to other hosts.
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            if (!string.IsNullOrEmpty(apiKey))
                request.Headers.Add("x-api-key", apiKey);
            return await http.SendAsync(request, ct);
        }
        finally
        {
            _lastRequestAt = DateTimeOffset.Now;
            _gate.Release();
        }
    }
}
