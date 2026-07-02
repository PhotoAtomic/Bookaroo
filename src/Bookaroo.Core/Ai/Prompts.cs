using System.Text;
using Bookaroo.Core.Models;

namespace Bookaroo.Core.Ai;

public static class Prompts
{
    private static string LanguageName(string code) => code.ToLowerInvariant() switch
    {
        "it" => "Italian",
        "en" => "English",
        "fr" => "French",
        "de" => "German",
        "es" => "Spanish",
        var other => other,
    };

    public static (string System, string User) Selection(string topic, string language, IReadOnlyList<SourceCandidate> candidates, int count)
    {
        var system = "You are a research librarian selecting the most authoritative and relevant open sources " +
                     "for a short educational paper. You answer with structured JSON only.";

        var sb = new StringBuilder();
        sb.AppendLine($"Topic: {topic}");
        sb.AppendLine($"Paper language: {LanguageName(language)}");
        sb.AppendLine();
        sb.AppendLine($"Below are {candidates.Count} candidate sources (metadata only). " +
                      $"Select the best {count} for grounding the paper.");
        sb.AppendLine("Rules:");
        sb.AppendLine("- Prefer authoritative, on-topic sources over tangential ones.");
        sb.AppendLine("- Aim for diversity: include at least one encyclopedic source (Wikipedia) and at least one scholarly source (arXiv/Semantic Scholar/Crossref) when available.");
        sb.AppendLine("- English sources are fine even if the paper is in another language.");
        sb.AppendLine("- Return the numbers of the selected candidates.");
        sb.AppendLine();

        for (var i = 0; i < candidates.Count; i++)
        {
            var c = candidates[i];
            var summary = c.Summary.Length > 300 ? c.Summary[..300] + "…" : c.Summary;
            var authors = c.Authors.Count > 0 ? string.Join(", ", c.Authors.Take(3)) : "unknown authors";
            sb.AppendLine($"{i + 1}. [{c.SourceType}] {c.Title} — {authors}{(c.Year is { } y ? $" ({y})" : "")}");
            if (summary.Length > 0)
                sb.AppendLine($"   {summary}");
        }

        return (system, sb.ToString());
    }

    public static (string System, string User) Synthesis(
        string topic, string language, int pages,
        IReadOnlyList<(SourceRecord Record, string Excerpt)> sources)
    {
        var targetWords = pages * 500;
        var lang = LanguageName(language);

        var system =
            $"You are an expert academic writer. You write short educational papers in {lang}, " +
            "in the register of a scientific article: precise, neutral, well structured. " +
            "You ground factual claims in the numbered sources provided, blending them with your own knowledge, " +
            "and you cite them inline with bracketed numbers like [1]. " +
            "You never invent sources and you only cite the numbers you were given.";

        var sb = new StringBuilder();
        sb.AppendLine($"Write an educational paper in {lang} about: {topic}");
        sb.AppendLine();
        sb.AppendLine($"Length target: about {targetWords} words (±20%), i.e. roughly {pages} A4 pages.");
        sb.AppendLine("Structure: title, abstract (100-150 words, no citations), 3 to 6 sections, conclusions.");
        sb.AppendLine("Formatting: plain text only — paragraphs separated by blank lines, no markdown, no numbered headings (numbering is added later).");
        sb.AppendLine($"Citations: use [n] inline, where n is one of the source numbers below (1..{sources.Count}). Cite every source you actually rely on.");
        sb.AppendLine();
        sb.AppendLine("=== SOURCES ===");
        foreach (var (record, excerpt) in sources)
        {
            var c = record.Candidate;
            sb.AppendLine();
            sb.AppendLine($"[{record.Index}] {c.Title} ({c.SourceType}{(c.Year is { } y ? $", {y}" : "")})");
            sb.AppendLine(excerpt.Length > 0 ? excerpt : c.Summary);
        }

        return (system, sb.ToString());
    }
}
