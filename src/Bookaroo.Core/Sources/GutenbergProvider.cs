using System.Text.Json;
using Bookaroo.Core.Models;

namespace Bookaroo.Core.Sources;

public sealed class GutenbergProvider(PoliteHttpClient http) : ISourceProvider
{
    public string Name => "Project Gutenberg";

    public async Task<IReadOnlyList<SourceCandidate>> SearchAsync(string query, string language, int limit, CancellationToken ct)
    {
        var url = $"https://gutendex.com/books?search={Uri.EscapeDataString(query)}";
        using var doc = JsonDocument.Parse(await http.GetStringAsync(url, ct));

        var results = new List<SourceCandidate>();
        foreach (var book in doc.RootElement.GetProperty("results").EnumerateArray().Take(limit))
        {
            var id = book.GetProperty("id").GetInt32();
            var title = book.GetProperty("title").GetString();
            if (title is null)
                continue;

            string? textUrl = null;
            if (book.TryGetProperty("formats", out var formats) && formats.ValueKind == JsonValueKind.Object)
            {
                textUrl = formats.EnumerateObject()
                    .Where(f => f.Name.StartsWith("text/plain", StringComparison.OrdinalIgnoreCase))
                    .Select(f => f.Value.GetString())
                    .FirstOrDefault(v => v is not null);
            }

            results.Add(new SourceCandidate
            {
                Id = id.ToString(),
                SourceType = SourceType.Gutenberg,
                Title = title,
                Authors = book.TryGetProperty("authors", out var authors) && authors.ValueKind == JsonValueKind.Array
                    ? authors.EnumerateArray()
                        .Select(a => a.TryGetProperty("name", out var n) ? n.GetString() : null)
                        .OfType<string>().ToList()
                    : [],
                Year = null, // Gutendex exposes author life dates, not publication year
                Url = $"https://www.gutenberg.org/ebooks/{id}",
                DownloadUrl = textUrl,
                Media = MediaType.Text,
                Summary = "Public-domain book (Project Gutenberg).",
            });
        }
        return results;
    }
}
