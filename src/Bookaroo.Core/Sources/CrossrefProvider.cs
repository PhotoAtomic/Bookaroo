using System.Text.Json;
using System.Text.RegularExpressions;
using Bookaroo.Core.Models;

namespace Bookaroo.Core.Sources;

public sealed partial class CrossrefProvider(PoliteHttpClient http, string contactEmail = "bookaroo@localhost") : ISourceProvider
{
    public string Name => "Crossref";

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex Tags();

    public async Task<IReadOnlyList<SourceCandidate>> SearchAsync(string query, string language, int limit, CancellationToken ct)
    {
        var url = "https://api.crossref.org/works" +
                  $"?query={Uri.EscapeDataString(query)}&rows={limit}" +
                  "&select=DOI,title,author,issued,URL,abstract" +
                  $"&mailto={Uri.EscapeDataString(contactEmail)}";
        using var doc = JsonDocument.Parse(await http.GetStringAsync(url, ct));

        var results = new List<SourceCandidate>();
        foreach (var item in doc.RootElement.GetProperty("message").GetProperty("items").EnumerateArray())
        {
            var doi = item.TryGetProperty("DOI", out var d) ? d.GetString() : null;
            var title = item.TryGetProperty("title", out var t) && t.ValueKind == JsonValueKind.Array && t.GetArrayLength() > 0
                ? t[0].GetString() : null;
            if (doi is null || string.IsNullOrWhiteSpace(title))
                continue;

            int? year = null;
            if (item.TryGetProperty("issued", out var issued) &&
                issued.TryGetProperty("date-parts", out var dp) &&
                dp.ValueKind == JsonValueKind.Array && dp.GetArrayLength() > 0 &&
                dp[0].ValueKind == JsonValueKind.Array && dp[0].GetArrayLength() > 0 &&
                dp[0][0].ValueKind == JsonValueKind.Number)
            {
                year = dp[0][0].GetInt32();
            }

            var summary = item.TryGetProperty("abstract", out var abs) ? abs.GetString() ?? "" : "";

            results.Add(new SourceCandidate
            {
                Id = doi,
                SourceType = SourceType.Crossref,
                Title = title!,
                Authors = item.TryGetProperty("author", out var authors) && authors.ValueKind == JsonValueKind.Array
                    ? authors.EnumerateArray()
                        .Select(a =>
                        {
                            var given = a.TryGetProperty("given", out var g) ? g.GetString() : null;
                            var family = a.TryGetProperty("family", out var f) ? f.GetString() : null;
                            return string.Join(' ', new[] { given, family }.Where(x => !string.IsNullOrEmpty(x)));
                        })
                        .Where(n => n.Length > 0).ToList()
                    : [],
                Year = year,
                Url = $"https://doi.org/{doi}",
                Doi = doi,
                DownloadUrl = null, // Unpaywall may upgrade this to an OA PDF; otherwise landing page snapshot
                Media = MediaType.Html,
                Summary = Tags().Replace(summary, " ").Trim(), // Crossref abstracts are JATS XML
            });
        }
        return results;
    }
}
