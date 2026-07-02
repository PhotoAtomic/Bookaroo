using AngleSharp.Html.Parser;
using Bookaroo.Core.Models;
using UglyToad.PdfPig;

namespace Bookaroo.Core.Text;

public static class ExcerptExtractor
{
    /// <summary>Extracts plain text from a local snapshot. Throws on unreadable files —
    /// the pipeline falls back to the candidate's abstract.</summary>
    public static string Extract(string localPath, MediaType media) => media switch
    {
        MediaType.Pdf => ExtractPdf(localPath),
        MediaType.Html => ExtractHtml(File.ReadAllText(localPath)),
        _ => File.ReadAllText(localPath),
    };

    private static string ExtractPdf(string path)
    {
        using var document = PdfDocument.Open(path);
        var pages = document.GetPages().Select(p => p.Text);
        return string.Join("\n\n", pages);
    }

    private static string ExtractHtml(string html)
    {
        var doc = new HtmlParser().ParseDocument(html);
        var paragraphs = doc.QuerySelectorAll("p, h1, h2, h3, h4, li")
            .Select(e => e.TextContent.Trim())
            .Where(t => t.Length > 0);
        var text = string.Join("\n\n", paragraphs);
        return text.Length > 0 ? text : doc.Body?.TextContent ?? "";
    }

    /// <summary>Keeps ~70% from the head and ~30% from the tail, cut on paragraph
    /// (or sentence) boundaries, joined by a "[...]" marker.</summary>
    public static string Truncate(string text, int budget)
    {
        text = text.Trim();
        if (text.Length <= budget)
            return text;

        const string marker = "\n\n[...]\n\n";
        var headBudget = (int)(budget * 0.7);
        var tailBudget = budget - headBudget - marker.Length;

        var head = CutAtBoundary(text[..headBudget], fromEnd: true);
        var tailRaw = text[^tailBudget..];
        var tail = CutAtBoundary(tailRaw, fromEnd: false);

        return head + marker + tail;
    }

    private static string CutAtBoundary(string chunk, bool fromEnd)
    {
        // Prefer a paragraph break, then a sentence end; keep at least half the chunk.
        var min = chunk.Length / 2;
        foreach (var boundary in new[] { "\n\n", ". " })
        {
            var idx = fromEnd ? chunk.LastIndexOf(boundary, StringComparison.Ordinal)
                              : chunk.IndexOf(boundary, StringComparison.Ordinal);
            if (fromEnd && idx >= min)
                return chunk[..(idx + (boundary == ". " ? 1 : 0))].TrimEnd();
            if (!fromEnd && idx >= 0 && idx <= chunk.Length - min)
                return chunk[(idx + boundary.Length)..].TrimStart();
        }
        return chunk.Trim();
    }
}
