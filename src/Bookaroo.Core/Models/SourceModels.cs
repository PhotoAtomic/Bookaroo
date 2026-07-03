using System.Text.Json.Serialization;

namespace Bookaroo.Core.Models;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum SourceType
{
    Arxiv,
    Wikipedia,
    SemanticScholar,
    Crossref,
    Gutenberg,
    Web,
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum MediaType
{
    Pdf,
    Html,
    Text,
}

/// <summary>A source found during search, before any download happens.</summary>
public sealed record SourceCandidate
{
    /// <summary>Provider-scoped identifier (arXiv id, DOI, page title, Gutenberg id...).</summary>
    public required string Id { get; init; }

    public required SourceType SourceType { get; init; }

    public required string Title { get; init; }

    public IReadOnlyList<string> Authors { get; init; } = [];

    public int? Year { get; init; }

    /// <summary>Canonical public URL — this is what goes in the bibliography.</summary>
    public required string Url { get; init; }

    /// <summary>DOI when known (Crossref, Semantic Scholar) — lets Unpaywall find an open-access copy.</summary>
    public string? Doi { get; init; }

    /// <summary>Directly fetchable artifact (PDF, REST HTML, plain text). Null = snapshot the Url itself.</summary>
    public string? DownloadUrl { get; init; }

    public MediaType Media { get; init; } = MediaType.Html;

    /// <summary>Abstract / snippet shown to the LLM during source selection.</summary>
    public string Summary { get; init; } = "";
}

/// <summary>One entry of sources.json — a candidate plus the outcome of its local snapshot.</summary>
public sealed record SourceRecord
{
    /// <summary>1-based citation key: [n] in the paper text.</summary>
    public required int Index { get; init; }

    public required SourceCandidate Candidate { get; init; }

    /// <summary>Path relative to the paper folder, forward slashes (e.g. "references/01-foo.pdf").</summary>
    public string? LocalFile { get; init; }

    public required DateTimeOffset AccessedAt { get; init; }

    public bool DownloadOk { get; init; }

    public string? Error { get; init; }

    /// <summary>Human-readable citation text, generated in C# (never by the LLM).</summary>
    public string FormattedCitation { get; init; } = "";
}
