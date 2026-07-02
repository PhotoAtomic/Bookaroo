using System.Text.Json;
using Bookaroo.Core.Models;

namespace Bookaroo.Core.Pipeline;

public sealed record PaperSummary(string Slug, string Title, DateTimeOffset CreatedAt, int SourceCount, bool HasPdf);

/// <summary>Rediscovers finished papers from disk — no database.</summary>
public static class PaperCatalog
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static IReadOnlyList<PaperSummary> Scan(string papersDirectory)
    {
        var root = new DirectoryInfo(papersDirectory);
        if (!root.Exists)
            return [];

        var summaries = new List<PaperSummary>();
        foreach (var dir in root.EnumerateDirectories())
        {
            if (dir.Name.StartsWith(".tmp-", StringComparison.Ordinal))
                continue;

            var paperJson = Path.Combine(dir.FullName, "paper.json");
            if (!File.Exists(paperJson))
                continue;

            try
            {
                var paper = JsonSerializer.Deserialize<PaperDocument>(File.ReadAllText(paperJson), JsonOptions);
                if (paper is null)
                    continue;

                var sourcesJson = Path.Combine(dir.FullName, "sources.json");
                var sourceCount = File.Exists(sourcesJson)
                    ? JsonSerializer.Deserialize<List<SourceRecord>>(File.ReadAllText(sourcesJson), JsonOptions)?.Count ?? 0
                    : 0;

                summaries.Add(new PaperSummary(
                    dir.Name,
                    paper.Title,
                    dir.CreationTime,
                    sourceCount,
                    File.Exists(Path.Combine(dir.FullName, "paper.pdf"))));
            }
            catch (JsonException)
            {
                // corrupted folder -> skip
            }
        }

        return summaries.OrderByDescending(s => s.CreatedAt).ToList();
    }

    /// <summary>Removes stale .tmp-* work directories left behind by crashed runs.</summary>
    public static void CleanupTempDirectories(string papersDirectory, TimeSpan olderThan)
    {
        var root = new DirectoryInfo(papersDirectory);
        if (!root.Exists)
            return;

        foreach (var dir in root.EnumerateDirectories(".tmp-*"))
        {
            if (DateTime.Now - dir.CreationTime > olderThan)
            {
                try { dir.Delete(recursive: true); } catch { /* best effort */ }
            }
        }
    }
}
