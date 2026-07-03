using System.Text.Json;
using Bookaroo.Core.Models;

namespace Bookaroo.Core.Sources;

public sealed class WikipediaProvider(PoliteHttpClient http) : ISourceProvider
{
    public string Name => "Wikipedia";

    public async Task<IReadOnlyList<SourceCandidate>> SearchAsync(string query, string language, int limit, CancellationToken ct)
    {
        var langs = language.Equals("en", StringComparison.OrdinalIgnoreCase)
            ? new[] { "en" }
            : new[] { language.ToLowerInvariant(), "en" };

        var results = new List<SourceCandidate>();
        var seenTitles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var lang in langs)
        {
            var perLang = Math.Max(2, limit / langs.Length);
            var url = $"https://{lang}.wikipedia.org/w/rest.php/v1/search/page?q={Uri.EscapeDataString(query)}&limit={perLang}";
            using var doc = JsonDocument.Parse(await http.GetStringAsync(url, ct));

            foreach (var page in doc.RootElement.GetProperty("pages").EnumerateArray())
            {
                var title = page.GetProperty("title").GetString();
                if (title is null || !seenTitles.Add(title))
                    continue;

                var description = page.TryGetProperty("description", out var d) ? d.GetString() : null;

                results.Add(new SourceCandidate
                {
                    Id = $"{lang}:{title}",
                    SourceType = SourceType.Wikipedia,
                    Title = title,
                    Url = $"https://{lang}.wikipedia.org/wiki/{Uri.EscapeDataString(title.Replace(' ', '_'))}",
                    DownloadUrl = $"https://{lang}.wikipedia.org/api/rest_v1/page/html/{Uri.EscapeDataString(title)}",
                    Media = MediaType.Html,
                    Summary = description ?? "",
                });
            }
        }
        return results;
    }
}
