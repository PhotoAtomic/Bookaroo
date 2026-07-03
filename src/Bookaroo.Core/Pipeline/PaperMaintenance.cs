using System.Text.Json;
using Bookaroo.Core.Models;
using Bookaroo.Core.Rendering;

namespace Bookaroo.Core.Pipeline;

/// <summary>Per-paper metadata not part of the LLM schema (kept alongside paper.json/sources.json).</summary>
public sealed record PaperMeta(string Language, bool IsThesis);

public static class PaperMaintenance
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.Create(System.Text.Unicode.UnicodeRanges.All),
    };

    private static readonly JsonSerializerOptions ReadOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    /// <summary>
    /// One-time self-heal for papers generated before double-escape normalization existed:
    /// re-normalizes paper.json and re-renders paper.pdf for any paper whose text still
    /// contains literal \uXXXX escapes. Returns the number of papers repaired. Best effort.
    /// </summary>
    public static int RepairEncodings(string papersDirectory, string fallbackLanguage)
    {
        var root = new DirectoryInfo(papersDirectory);
        if (!root.Exists)
            return 0;

        var repaired = 0;
        foreach (var dir in root.EnumerateDirectories())
        {
            if (dir.Name.StartsWith(".tmp-", StringComparison.Ordinal))
                continue;

            var paperPath = Path.Combine(dir.FullName, "paper.json");
            var sourcesPath = Path.Combine(dir.FullName, "sources.json");
            if (!File.Exists(paperPath) || !File.Exists(sourcesPath))
                continue;

            try
            {
                var rawPaper = File.ReadAllText(paperPath);
                if (!rawPaper.Contains(@"\u", StringComparison.OrdinalIgnoreCase))
                    continue; // nothing to fix

                var paper = JsonSerializer.Deserialize<PaperDocument>(rawPaper, ReadOptions);
                var sources = JsonSerializer.Deserialize<List<SourceRecord>>(File.ReadAllText(sourcesPath), ReadOptions);
                if (paper is null || sources is null)
                    continue;

                var fixedPaper = TextNormalizer.Normalize(paper);
                var language = ReadLanguage(dir.FullName) ?? fallbackLanguage;

                File.WriteAllText(paperPath, JsonSerializer.Serialize(fixedPaper, JsonOptions));
                PdfRenderer.Render(fixedPaper, sources, language, Path.Combine(dir.FullName, "paper.pdf"));
                repaired++;
            }
            catch
            {
                // best effort — a single unreadable paper never blocks startup
            }
        }
        return repaired;
    }

    private static string? ReadLanguage(string paperDir)
    {
        var metaPath = Path.Combine(paperDir, "meta.json");
        if (!File.Exists(metaPath))
            return null;
        try
        {
            return JsonSerializer.Deserialize<PaperMeta>(File.ReadAllText(metaPath), ReadOptions)?.Language;
        }
        catch
        {
            return null;
        }
    }
}
