using System.Text.RegularExpressions;
using Bookaroo.Core.Localization;
using Bookaroo.Core.Models;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Bookaroo.Core.Rendering;

public static partial class PdfRenderer
{
    static PdfRenderer() => QuestPDF.Settings.License = LicenseType.Community;

    [GeneratedRegex(@"(\[\d+\])")]
    private static partial Regex CitationToken();

    /// <summary>
    /// Renders the paper to <paramref name="outputPdfPath"/>. Bibliography entries link to
    /// the local snapshot (relative path, portable folder) and to the original URL;
    /// [n] citations in the body link to the bibliography entry.
    /// </summary>
    public static void Render(PaperDocument paper, IReadOnlyList<SourceRecord> sources, string language, string outputPdfPath)
    {
        var l = L.For(language);
        var citable = sources.Where(s => s.DownloadOk || paper.CitedSources.Contains(s.Index)).ToList();
        var validIndices = citable.Select(s => s.Index).ToHashSet();

        Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(2.2f, Unit.Centimetre);
                page.DefaultTextStyle(x => x.FontSize(10.5f).FontFamily("Georgia", "Times New Roman"));

                page.Content().Column(col =>
                {
                    col.Spacing(10);

                    col.Item().AlignCenter().Text(paper.Title).FontSize(17).Bold();
                    col.Item().AlignCenter().Text($"Bookaroo — {l.GeneratedOn} {DateTimeOffset.Now:yyyy-MM-dd}")
                        .FontSize(9).FontColor(Colors.Grey.Darken1);

                    col.Item().PaddingHorizontal(24).Text(t =>
                    {
                        t.Justify();
                        t.Span($"{l.Abstract}. ").Bold().Italic();
                        t.Span(paper.Abstract).Italic();
                    });

                    var sectionNumber = 0;
                    foreach (var section in paper.Sections)
                    {
                        sectionNumber++;
                        col.Item().PaddingTop(6).Text($"{sectionNumber}. {section.Heading}").FontSize(12.5f).Bold();
                        WriteBody(col, section.Content, validIndices);
                    }

                    col.Item().PaddingTop(6).Text($"{sectionNumber + 1}. {l.Conclusions}").FontSize(12.5f).Bold();
                    WriteBody(col, paper.Conclusions, validIndices);

                    col.Item().PaddingTop(10).Text(l.Bibliography).FontSize(12.5f).Bold();
                    foreach (var s in citable.OrderBy(s => s.Index))
                        col.Item().Section($"bib-{s.Index}").Text(t => WriteBibliographyEntry(t, s, l));
                });

                page.Footer().AlignCenter().Text(t =>
                {
                    t.DefaultTextStyle(x => x.FontSize(9).FontColor(Colors.Grey.Darken1));
                    t.CurrentPageNumber();
                    t.Span(" / ");
                    t.TotalPages();
                });
            });
        }).GeneratePdf(outputPdfPath);
    }

    private static void WriteBody(ColumnDescriptor col, string content, HashSet<int> validIndices)
    {
        var paragraphs = content.Split("\n\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var paragraph in paragraphs)
        {
            col.Item().Text(t =>
            {
                t.Justify();
                foreach (var part in CitationToken().Split(paragraph.Replace("\n", " ")))
                {
                    if (part.Length == 0)
                        continue;

                    if (part[0] == '[' && part[^1] == ']' && int.TryParse(part[1..^1], out var n))
                    {
                        // valid citation -> internal link; stray index -> dropped
                        if (validIndices.Contains(n))
                            t.SectionLink(part, $"bib-{n}").FontColor(Colors.Blue.Darken2);
                    }
                    else
                    {
                        t.Span(part);
                    }
                }
            });
        }
    }

    private static void WriteBibliographyEntry(TextDescriptor t, SourceRecord s, L l)
    {
        t.DefaultTextStyle(x => x.FontSize(9.5f));
        t.Span($"[{s.Index}] ").Bold();
        t.Span(s.FormattedCitation);

        if (s.DownloadOk && s.LocalFile is not null)
        {
            t.Span(" — ");
            t.Hyperlink($"[{l.LocalCopy}]", s.LocalFile).FontColor(Colors.Blue.Darken2);
        }

        t.Span(" — ");
        t.Hyperlink("[URL]", s.Candidate.Url).FontColor(Colors.Blue.Darken2);
    }
}
