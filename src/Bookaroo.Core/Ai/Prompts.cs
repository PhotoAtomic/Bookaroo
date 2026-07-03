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

    public static (string System, string User) SearchPlanning(string topic, string language)
    {
        var system = "You turn a paper topic into effective search-engine queries. You answer with structured JSON only.";
        var user =
            $"Paper topic (in {LanguageName(language)}): {topic}\n\n" +
            "Produce 1 to 3 short ENGLISH search queries (2-5 words each) to find relevant sources on " +
            "arXiv, Wikipedia, Semantic Scholar, Crossref and Project Gutenberg.\n" +
            "Rules: no punctuation, no boolean operators, focus on the core subject " +
            "(ignore incidental details like the programming language of an example or the requested format).";
        return (system, user);
    }

    public static (string System, string User) SearchPlan(string topic, string language, string? thesis = null)
    {
        var system = "You turn a study topic into effective search-engine queries. You answer with structured JSON only.";

        const string commonRules =
            "Rules:\n" +
            "- Write the queries in English (that is where most sources are indexed), even if the topic is in another language.\n" +
            "- 2 to 5 words each, keywords only. No punctuation, no quotes, no boolean operators, no field prefixes.\n" +
            "- Capture the core concept, not incidental words. Ignore meta-words like 'theory', 'introduction', " +
            "'simple', 'prototype', 'tutorial', or an implementation language/framework unless it is the actual subject.\n";

        if (thesis is not null)
        {
            var user =
                $"Title/topic (written in {LanguageName(language)}): {topic}\n\n" +
                $"The user proposes the following idea/thesis to be evaluated against the literature:\n{thesis}\n\n" +
                "Decompose the thesis into its distinct verifiable claims, then produce 2 or 3 short search queries, " +
                "each targeting a different claim, so the retrieved sources can support OR contradict the thesis.\n" +
                commonRules;
            return (system, user);
        }

        return (system,
            $"Topic (written in {LanguageName(language)}): {topic}\n\n" +
            "Produce 1 or 2 short search queries that academic databases (arXiv, Semantic Scholar, Crossref) " +
            "and Wikipedia would match well for this topic.\n" +
            commonRules +
            "- Example: topic \"spiking neural network: teoria e costruzione di un prototipo in .NET\" -> " +
            "[\"spiking neural networks\", \"neuromorphic computing\"] (drop 'theory', 'prototype', '.NET').");
    }

    public static (string System, string User) Selection(string topic, string language, IReadOnlyList<SourceCandidate> candidates, int count, string? thesis = null)
    {
        var system = "You are a research librarian selecting the most authoritative and relevant open sources " +
                     "for a short educational paper. You answer with structured JSON only.";

        var sb = new StringBuilder();
        sb.AppendLine($"Topic: {topic}");
        if (thesis is not null)
        {
            sb.AppendLine($"The sources will be used to EVALUATE this user thesis:\n{thesis}");
            sb.AppendLine("Prefer sources that bear directly on the thesis's claims — evidence FOR and AGAINST are equally valuable.");
        }
        sb.AppendLine($"Paper language: {LanguageName(language)}");
        sb.AppendLine();
        sb.AppendLine($"Below are {candidates.Count} candidate sources (metadata only). " +
                      $"Select the best {count} for grounding the paper.");
        sb.AppendLine("Rules:");
        sb.AppendLine("- Relevance is the priority: only pick sources genuinely about the topic. It is better to return FEWER sources than to include off-topic ones.");
        sb.AppendLine($"- If a candidate is clearly unrelated to \"{topic}\" (a different field, a coincidental keyword match), DO NOT select it, even to reach the target count.");
        sb.AppendLine("- Among on-topic sources, aim for diversity: at least one encyclopedic source (Wikipedia) and at least one scholarly source (arXiv/Semantic Scholar/Crossref) when available.");
        sb.AppendLine("- English sources are fine even if the paper is in another language.");
        sb.AppendLine("- Return the numbers of the selected candidates (may be fewer than the target if not enough are relevant).");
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
        IReadOnlyList<(SourceRecord Record, string Excerpt)> sources,
        string? thesis = null)
    {
        var targetWords = pages * 500;
        var lang = LanguageName(language);

        var system =
            $"You are an expert academic writer. You write short educational papers in {lang}, " +
            "in the register of a scientific article: precise, neutral, well structured. " +
            "You ground factual claims in the numbered sources provided, blending them with your own knowledge, " +
            "and you cite them inline with bracketed numbers like [1]. " +
            "You never invent sources and you only cite the numbers you were given." +
            (thesis is null
                ? ""
                : " When evaluating a user's thesis you are rigorous and intellectually honest: " +
                  "you weigh evidence for and against impartially, you never flatter the author, " +
                  "and if the evidence contradicts the thesis you say so plainly.");

        var sb = new StringBuilder();
        if (thesis is null)
        {
            sb.AppendLine($"Write an educational paper in {lang} about: {topic}");
        }
        else
        {
            sb.AppendLine($"Write an evaluation paper in {lang}. Title/topic: {topic}");
            sb.AppendLine();
            sb.AppendLine($"The author proposes this thesis:\n{thesis}");
            sb.AppendLine();
            sb.AppendLine("Required approach:");
            sb.AppendLine("1. Present the thesis faithfully and decompose it into its key verifiable claims.");
            sb.AppendLine("2. For each claim, examine what the sources say: supporting evidence, contradicting evidence, open questions. Cite [n].");
            sb.AppendLine("3. In the conclusions, deliver a clear verdict: supported / partially supported / contradicted / insufficient evidence — with the reasoning. Do not hedge to be polite; do not overstate beyond what the sources justify.");
        }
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
