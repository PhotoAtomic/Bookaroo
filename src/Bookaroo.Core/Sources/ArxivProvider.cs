using System.Xml.Linq;
using Bookaroo.Core.Models;

namespace Bookaroo.Core.Sources;

public sealed class ArxivProvider(PoliteHttpClient http) : ISourceProvider
{
    private static readonly XNamespace Atom = "http://www.w3.org/2005/Atom";

    public string Name => "arXiv";

    public async Task<IReadOnlyList<SourceCandidate>> SearchAsync(string query, string language, int limit, CancellationToken ct)
    {
        // arXiv's search_query uses ':' and boolean operators as syntax — strip punctuation
        // from the free text so a topic like "foo: bar" doesn't corrupt the field query.
        var clean = new string(query.Select(c => char.IsLetterOrDigit(c) ? c : ' ').ToArray());
        clean = string.Join(' ', clean.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (clean.Length == 0)
            return [];
        var url = $"https://export.arxiv.org/api/query?search_query=all:{Uri.EscapeDataString(clean)}&max_results={limit}&sortBy=relevance";
        var xml = await http.GetStringAsync(url, ct);
        var doc = XDocument.Parse(xml);

        var results = new List<SourceCandidate>();
        foreach (var entry in doc.Root?.Elements(Atom + "entry") ?? [])
        {
            var absUrl = entry.Element(Atom + "id")?.Value?.Trim();
            var title = Normalize(entry.Element(Atom + "title")?.Value);
            if (absUrl is null || title.Length == 0)
                continue;

            // id looks like https://arxiv.org/abs/2101.00001v2
            var arxivId = absUrl[(absUrl.LastIndexOf("/abs/", StringComparison.Ordinal) + 5)..];

            results.Add(new SourceCandidate
            {
                Id = arxivId,
                SourceType = SourceType.Arxiv,
                Title = title,
                Authors = entry.Elements(Atom + "author")
                    .Select(a => a.Element(Atom + "name")?.Value ?? "")
                    .Where(n => n.Length > 0).ToList(),
                Year = DateTimeOffset.TryParse(entry.Element(Atom + "published")?.Value, out var published)
                    ? published.Year : null,
                Url = absUrl,
                DownloadUrl = $"https://arxiv.org/pdf/{arxivId}",
                Media = MediaType.Pdf,
                Summary = Normalize(entry.Element(Atom + "summary")?.Value),
            });
        }
        return results;
    }

    private static string Normalize(string? text) =>
        text is null ? "" : string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
