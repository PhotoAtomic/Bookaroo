using System.Text.Json;
using Bookaroo.Core.Models;

namespace Bookaroo.Core.Sources;

/// <summary>
/// Resolves a legal open-access copy of a DOI via the free Unpaywall API
/// (https://unpaywall.org/products/api — no account needed, an email is requested for politeness).
/// Turns paywalled publisher landing pages into downloadable OA PDFs when one exists.
/// </summary>
public sealed class UnpaywallResolver(PoliteHttpClient http, string contactEmail)
{
    /// <summary>Returns the candidate upgraded with an OA download URL when Unpaywall finds one;
    /// otherwise the candidate unchanged. Never throws.</summary>
    public async Task<(SourceCandidate Candidate, bool Upgraded)> ResolveAsync(SourceCandidate candidate, CancellationToken ct)
    {
        if (candidate.Doi is null || candidate.DownloadUrl is not null)
            return (candidate, false);

        try
        {
            var url = $"https://api.unpaywall.org/v2/{Uri.EscapeDataString(candidate.Doi)}?email={Uri.EscapeDataString(contactEmail)}";
            using var response = await http.GetAsync(url, ct);
            if (!response.IsSuccessStatusCode)
                return (candidate, false); // unknown DOI (404) or service hiccup -> keep as-is

            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            if (!doc.RootElement.TryGetProperty("best_oa_location", out var location) ||
                location.ValueKind != JsonValueKind.Object)
                return (candidate, false); // no open-access copy known

            var pdfUrl = location.TryGetProperty("url_for_pdf", out var pdf) && pdf.ValueKind == JsonValueKind.String
                ? pdf.GetString() : null;
            if (pdfUrl is not null)
                return (candidate with { DownloadUrl = pdfUrl, Media = MediaType.Pdf }, true);

            // No direct PDF but an OA landing page (e.g. institutional repository) still
            // snapshots far better than a paywalled doi.org redirect.
            var landingUrl = location.TryGetProperty("url", out var landing) && landing.ValueKind == JsonValueKind.String
                ? landing.GetString() : null;
            if (landingUrl is not null)
                return (candidate with { DownloadUrl = landingUrl }, true);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            // best effort (HTTP timeouts included) — the original candidate still works as before
            _ = ex;
        }
        return (candidate, false);
    }
}
