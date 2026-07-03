using System.ComponentModel;

namespace Bookaroo.Core.Models;

/// <summary>Structured output of the search-planning AI call.</summary>
public sealed record SearchPlan
{
    [Description("1 or 2 short English search queries (2-5 words each, no punctuation) that academic search engines would match for this topic")]
    public required List<string> Queries { get; init; }
}

/// <summary>Structured output of the source-selection AI call.</summary>
public sealed record SourceSelection
{
    [Description("Indices of the selected candidate sources, taken from the numbered list provided")]
    public required List<int> Selected { get; init; }
}

public sealed record PaperSection
{
    [Description("Short section heading, without numbering")]
    public required string Heading { get; init; }

    [Description("Plain-text paragraphs separated by blank lines. Cite sources inline as [n] using only the provided source numbers. No markdown.")]
    public required string Content { get; init; }
}

/// <summary>Structured output of the synthesis AI call — the whole paper.</summary>
public sealed record PaperDocument
{
    [Description("Paper title in the requested language")]
    public required string Title { get; init; }

    [Description("Abstract of about 100-150 words, single paragraph, no citations")]
    public required string Abstract { get; init; }

    [Description("3 to 6 body sections")]
    public required List<PaperSection> Sections { get; init; }

    [Description("Concluding paragraph(s), plain text")]
    public required string Conclusions { get; init; }

    [Description("Indices of the numbered sources actually cited in the text")]
    public required List<int> CitedSources { get; init; }
}

public sealed record GenerationRequest
{
    public required string Topic { get; init; }

    /// <summary>Optional user idea/theory. When set, the paper decomposes it into claims,
    /// searches evidence for each, and delivers a verdict (supported / refuted / inconclusive)
    /// instead of a plain expository paper.</summary>
    public string? Thesis { get; init; }

    public int Pages { get; init; } = 2;

    /// <summary>Requested number of sources to select and download (0 = provider default).
    /// Clamped to 2..12; "lite" providers (Ollama) are capped lower to fit their context.</summary>
    public int MaxSources { get; init; }

    public string Language { get; init; } = "it";
    public string Provider { get; init; } = "anthropic";
}

public sealed record PaperResult
{
    public required string Slug { get; init; }
    public required string Title { get; init; }
    /// <summary>Absolute path of the generated PDF.</summary>
    public required string PdfPath { get; init; }
    public required IReadOnlyList<SourceRecord> Sources { get; init; }
}
