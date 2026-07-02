using Bookaroo.Core.Localization;
using Bookaroo.Core.Models;

namespace Bookaroo.Core.Rendering;

public static class CitationFormatter
{
    /// <summary>Deterministic citation text: "Authors (Year). Title. SourceType, accessed on date."</summary>
    public static string Format(SourceCandidate c, DateTimeOffset accessedAt, L l)
    {
        var authors = c.Authors.Count switch
        {
            0 => null,
            1 => c.Authors[0],
            2 => $"{c.Authors[0]}, {c.Authors[1]}",
            _ => $"{c.Authors[0]} et al.",
        };

        var parts = new List<string>();
        if (authors is not null)
            parts.Add(c.Year is { } y ? $"{authors} ({y})." : $"{authors}.");
        else if (c.Year is { } y)
            parts.Add($"({y}).");

        parts.Add($"{c.Title.TrimEnd('.')}.");
        parts.Add($"{SourceLabel(c.SourceType)}, {l.AccessedOn} {accessedAt:yyyy-MM-dd}.");
        return string.Join(" ", parts);
    }

    private static string SourceLabel(SourceType type) => type switch
    {
        SourceType.Arxiv => "arXiv",
        SourceType.Wikipedia => "Wikipedia",
        SourceType.SemanticScholar => "Semantic Scholar",
        SourceType.Crossref => "Crossref",
        SourceType.Gutenberg => "Project Gutenberg",
        _ => "Web",
    };
}
