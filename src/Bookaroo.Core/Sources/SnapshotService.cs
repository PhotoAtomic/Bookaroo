using System.Net;
using System.Text;
using AngleSharp.Html.Parser;
using Bookaroo.Core.Localization;
using Bookaroo.Core.Models;
using Bookaroo.Core.Rendering;
using Bookaroo.Core.Slugs;

namespace Bookaroo.Core.Sources;

/// <summary>Downloads a complete local copy of a source into the paper's references folder.
/// Rate limiting and backoff are delegated to <see cref="PoliteHttpClient"/>.</summary>
public sealed class SnapshotService(PoliteHttpClient http)
{
    private const long MaxPdfBytes = 30 * 1024 * 1024;

    public async Task<SourceRecord> FetchAsync(SourceCandidate candidate, int index, string referencesDir, string language, CancellationToken ct)
    {
        var accessedAt = DateTimeOffset.Now;
        var l = L.For(language);
        var record = new SourceRecord
        {
            Index = index,
            Candidate = candidate,
            AccessedAt = accessedAt,
            DownloadOk = false,
            FormattedCitation = CitationFormatter.Format(candidate, accessedAt, l),
        };

        try
        {
            Directory.CreateDirectory(referencesDir);
            var extension = candidate.Media switch
            {
                MediaType.Pdf => "pdf",
                MediaType.Text => "txt",
                _ => "html",
            };
            var fileName = $"{index:00}-{SlugHelper.Slugify(candidate.Title, 40)}.{extension}";
            var fullPath = Path.Combine(referencesDir, fileName);
            var sourceUrl = candidate.DownloadUrl ?? candidate.Url;

            switch (candidate.Media)
            {
                case MediaType.Pdf:
                    await DownloadPdfAsync(sourceUrl, fullPath, ct);
                    break;
                case MediaType.Text:
                    await File.WriteAllTextAsync(fullPath, await http.GetStringAsync(sourceUrl, ct), Encoding.UTF8, ct);
                    break;
                default:
                    await File.WriteAllTextAsync(fullPath, await SnapshotHtmlAsync(candidate, sourceUrl, ct), Encoding.UTF8, ct);
                    break;
            }

            return record with { DownloadOk = true, LocalFile = $"references/{fileName}" };
        }
        // an HTTP timeout is a TaskCanceledException: treat it as a failed download,
        // only a real caller cancellation may propagate
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            return record with { Error = ex.Message };
        }
    }

    private async Task DownloadPdfAsync(string url, string fullPath, CancellationToken ct)
    {
        using var response = await http.GetAsync(url, ct, HttpCompletionOption.ResponseHeadersRead);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength is > MaxPdfBytes)
            throw new InvalidOperationException($"PDF larger than {MaxPdfBytes / (1024 * 1024)} MB");

        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        await using var file = File.Create(fullPath);
        var buffer = new byte[81920];
        long total = 0;
        int read;
        while ((read = await stream.ReadAsync(buffer, ct)) > 0)
        {
            total += read;
            if (total > MaxPdfBytes)
                throw new InvalidOperationException($"PDF larger than {MaxPdfBytes / (1024 * 1024)} MB");
            await file.WriteAsync(buffer.AsMemory(0, read), ct);
        }

        file.Position = 0;
        var magic = new byte[4];
        await file.ReadExactlyAsync(magic, ct);
        if (!magic.AsSpan().SequenceEqual("%PDF"u8))
            throw new InvalidOperationException("Downloaded file is not a PDF");
    }

    /// <summary>Fetches a page and produces a self-contained, script-free HTML snapshot with an origin banner.</summary>
    private async Task<string> SnapshotHtmlAsync(SourceCandidate candidate, string sourceUrl, CancellationToken ct)
    {
        var rawHtml = await http.GetStringAsync(sourceUrl, ct);
        string bodyHtml;

        if (candidate.SourceType == SourceType.Wikipedia)
        {
            // Wikipedia REST HTML is already self-contained article content — just strip scripts.
            bodyHtml = StripScripts(rawHtml);
        }
        else
        {
            var reader = new SmartReader.Reader(sourceUrl, rawHtml);
            var article = reader.GetArticle();
            bodyHtml = article.IsReadable && !string.IsNullOrWhiteSpace(article.Content)
                ? article.Content
                : StripScripts(rawHtml);
        }

        return $$"""
            <!DOCTYPE html>
            <html>
            <head>
            <meta charset="utf-8">
            <title>{{WebUtility.HtmlEncode(candidate.Title)}}</title>
            <style>body{max-width:52em;margin:2em auto;padding:0 1em;font-family:Georgia,serif;line-height:1.5}
            .bookaroo-banner{background:#f5f2e8;border:1px solid #d8d2c0;padding:.6em 1em;font-family:sans-serif;font-size:.85em}</style>
            </head>
            <body>
            <div class="bookaroo-banner">Snapshot Bookaroo — {{WebUtility.HtmlEncode(candidate.Title)}} —
            <a href="{{WebUtility.HtmlEncode(candidate.Url)}}">{{WebUtility.HtmlEncode(candidate.Url)}}</a> — {{DateTimeOffset.Now:yyyy-MM-dd}}</div>
            {{bodyHtml}}
            </body>
            </html>
            """;
    }

    private static string StripScripts(string html)
    {
        var parser = new HtmlParser();
        var doc = parser.ParseDocument(html);
        foreach (var node in doc.QuerySelectorAll("script, iframe, noscript").ToList())
            node.Remove();
        return doc.Body?.InnerHtml ?? html;
    }
}
