using System.Text.Json;
using System.Text.Json.Serialization;
using Bookaroo.Core.Ai;
using Bookaroo.Core.Models;
using Bookaroo.Core.Rendering;
using Bookaroo.Core.Slugs;
using Bookaroo.Core.Sources;
using Bookaroo.Core.Text;

namespace Bookaroo.Core.Pipeline;

public sealed record JobProgress(string Stage, double Percent, string? LogLine = null);

public sealed class PaperGenerator(
    IReadOnlyList<ISourceProvider> providers,
    SnapshotService snapshots,
    UnpaywallResolver unpaywall,
    ChatClientFactory chatFactory,
    BookarooOptions options)
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        // keep accented characters literal in the manifest instead of ù escapes
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.Create(System.Text.Unicode.UnicodeRanges.All),
    };

    public async Task<PaperResult> GenerateAsync(GenerationRequest request, IProgress<JobProgress> progress, CancellationToken ct)
    {
        var papersDir = Path.GetFullPath(options.PapersDirectory);
        Directory.CreateDirectory(papersDir);
        var tmpDir = Path.Combine(papersDir, $".tmp-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmpDir);

        try
        {
            var chatClient = chatFactory.Create(request.Provider);

            progress.Report(new("search", 0.03, request.Thesis is null
                ? "Pianificazione delle query di ricerca"
                : "Scomposizione della tesi in query di ricerca"));
            var queries = await PlanQueriesAsync(chatClient, request, progress, ct);

            var sourceTarget = EffectiveSourceTarget(
                request.MaxSources,
                chatFactory.IsLite(request.Provider),
                chatFactory.MaxSelectedSources(request.Provider));

            progress.Report(new("search", 0.05, $"Ricerca fonti ({string.Join(", ", queries)})"));
            var candidates = await SearchAsync(request, queries, sourceTarget, progress, ct);
            if (candidates.Count == 0)
                throw new InvalidOperationException(
                    "Nessuna fonte trovata. Prova a riformulare l'argomento (una frase inglese di solito trova più fonti).");

            progress.Report(new("select", 0.20, $"{candidates.Count} candidati trovati, selezione in corso"));
            var selected = await SelectAsync(chatClient, request, candidates, sourceTarget, ct);
            progress.Report(new("select", 0.30, $"Selezionate {selected.Count} fonti"));

            progress.Report(new("snapshot", 0.31, "Ricerca versioni open access (Unpaywall)"));
            selected = await ResolveOpenAccessAsync(selected, progress, ct);

            progress.Report(new("snapshot", 0.32, "Download delle copie locali"));
            var records = await SnapshotAsync(selected, tmpDir, request.Language, progress, ct);
            var cited = records.Where(r => r.DownloadOk).ToList();
            if (cited.Count == 0)
                progress.Report(new("snapshot", 0.55, "Attenzione: nessuna fonte scaricata, il paper si baserà sulla conoscenza del modello"));

            progress.Report(new("excerpt", 0.58, "Estrazione del testo dalle fonti"));
            var budget = chatFactory.PerSourceCharBudget(request.Provider);
            var withExcerpts = cited.Select(r => (Record: r, Excerpt: SafeExcerpt(r, tmpDir, budget))).ToList();

            progress.Report(new("synthesize", 0.60, request.Thesis is null
                ? $"Sintesi del paper ({request.Provider})"
                : $"Valutazione della tesi con le fonti ({request.Provider})"));
            var (system, user) = Prompts.Synthesis(request.Topic, request.Language, request.Pages, withExcerpts, request.Thesis);
            var paper = await StructuredAi.GetAsync<PaperDocument>(chatClient, system, user, ct);
            paper = TextNormalizer.Normalize(paper); // repair double-escaped \uXXXX from some models
            paper = Sanitize(paper, cited.Select(r => r.Index).ToHashSet());

            progress.Report(new("persist", 0.86, "Scrittura manifest e metadati"));
            await File.WriteAllTextAsync(Path.Combine(tmpDir, "paper.json"),
                JsonSerializer.Serialize(paper, JsonOptions), ct);
            await File.WriteAllTextAsync(Path.Combine(tmpDir, "sources.json"),
                JsonSerializer.Serialize(records, JsonOptions), ct);
            await File.WriteAllTextAsync(Path.Combine(tmpDir, "meta.json"),
                JsonSerializer.Serialize(new PaperMeta(request.Language, request.Thesis is not null), JsonOptions), ct);

            progress.Report(new("render", 0.90, "Generazione del PDF"));
            var pdfPath = Path.Combine(tmpDir, "paper.pdf");
            await Task.Run(() => PdfRenderer.Render(paper, records, request.Language, pdfPath), ct);

            var slug = SlugHelper.Unique(
                SlugHelper.Slugify(paper.Title),
                s => Directory.Exists(Path.Combine(papersDir, s)));
            var finalDir = Path.Combine(papersDir, slug);
            Directory.Move(tmpDir, finalDir);

            progress.Report(new("done", 1.0, $"Completato: {slug}"));
            return new PaperResult
            {
                Slug = slug,
                Title = paper.Title,
                PdfPath = Path.Combine(finalDir, "paper.pdf"),
                Sources = records,
            };
        }
        catch
        {
            try { Directory.Delete(tmpDir, recursive: true); } catch { /* best effort */ }
            throw;
        }
    }

    /// <summary>Asks the AI for a few good English search queries; falls back to the raw topic.</summary>
    private async Task<List<string>> PlanQueriesAsync(
        Microsoft.Extensions.AI.IChatClient chatClient, GenerationRequest request,
        IProgress<JobProgress> progress, CancellationToken ct)
    {
        try
        {
            var (system, user) = Prompts.SearchPlan(request.Topic, request.Language, request.Thesis);
            var plan = await StructuredAi.GetAsync<SearchPlan>(chatClient, system, user, ct);
            var queries = plan.Queries
                .Select(q => q.Trim())
                .Where(q => q.Length > 0)
                // keep the load on the free APIs low; a thesis gets one extra query to cover its claims
                .Take(request.Thesis is null ? 2 : 3)
                .ToList();
            if (queries.Count > 0)
                return queries;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            progress.Report(new("search", 0.04, $"Pianificazione query non riuscita ({ex.Message}), uso l'argomento grezzo"));
        }
        return [request.Topic];
    }

    private async Task<List<SourceCandidate>> SearchAsync(
        GenerationRequest request, IReadOnlyList<string> queries, int sourceTarget,
        IProgress<JobProgress> progress, CancellationToken ct)
    {
        // `limit` is just a query parameter — a larger candidate pool costs zero extra requests
        var perProvider = Math.Clamp(sourceTarget + 2, 6, 15);
        var tasks = providers.SelectMany(p => queries.Select(query => (Provider: p, Query: query)))
            .Select(async pair =>
            {
                var (p, query) = pair;
                try
                {
                    var found = await p.SearchAsync(query, request.Language, perProvider, ct);
                    progress.Report(new("search", 0.10, $"{p.Name} [{query}]: {found.Count} risultati"));
                    return found;
                }
                // HTTP timeouts surface as TaskCanceledException: a slow provider is a
                // skipped provider, never a failed job; only real cancellation propagates
                catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
                {
                    progress.Report(new("search", 0.10, $"{p.Name} [{query}]: non disponibile ({ex.Message})"));
                    return (IReadOnlyList<SourceCandidate>)[];
                }
            });

        var results = await Task.WhenAll(tasks);

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var candidates = new List<SourceCandidate>();
        foreach (var c in results.SelectMany(r => r))
        {
            var key = $"{c.Id}|{NormalizeTitle(c.Title)}";
            if (seen.Add(NormalizeTitle(c.Title)) && seen.Add(key))
                candidates.Add(c);
            if (candidates.Count >= options.MaxCandidateSources)
                break;
        }
        return candidates;
    }

    /// <summary>Resolves the source target: explicit request clamped to 2..12 (0 = provider
    /// default); lite providers are capped at 6 so excerpts still fit their context window.</summary>
    public static int EffectiveSourceTarget(int requested, bool isLite, int providerDefault)
    {
        var count = requested > 0 ? Math.Clamp(requested, 2, 12) : providerDefault;
        return isLite ? Math.Min(count, 6) : count;
    }

    private async Task<List<SourceCandidate>> SelectAsync(
        Microsoft.Extensions.AI.IChatClient chatClient, GenerationRequest request,
        List<SourceCandidate> candidates, int sourceTarget, CancellationToken ct)
    {
        var count = Math.Min(sourceTarget, candidates.Count);
        try
        {
            var (system, user) = Prompts.Selection(request.Topic, request.Language, candidates, count, request.Thesis);
            var selection = await StructuredAi.GetAsync<SourceSelection>(chatClient, system, user, ct);
            var picked = selection.Selected
                .Where(i => i >= 1 && i <= candidates.Count)
                .Distinct()
                .Take(count)
                .Select(i => candidates[i - 1])
                .ToList();
            if (picked.Count > 0)
                return picked;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            // fall through to the heuristic (HTTP timeouts included)
            _ = ex;
        }

        // Heuristic fallback: encyclopedic first, then scholarly with an abstract, then the rest.
        return candidates
            .OrderBy(c => c.SourceType switch
            {
                SourceType.Wikipedia => 0,
                SourceType.Arxiv => 1,
                SourceType.SemanticScholar => c.Summary.Length > 0 ? 2 : 4,
                SourceType.Crossref => 3,
                _ => 5,
            })
            .Take(count)
            .ToList();
    }

    /// <summary>Asks Unpaywall for a legal open-access copy of every DOI-bearing candidate
    /// that lacks a direct download (typically Crossref paywalled landing pages).</summary>
    private async Task<List<SourceCandidate>> ResolveOpenAccessAsync(
        List<SourceCandidate> selected, IProgress<JobProgress> progress, CancellationToken ct)
    {
        var resolved = await Task.WhenAll(selected.Select(async c =>
        {
            var (candidate, upgraded) = await unpaywall.ResolveAsync(c, ct);
            if (upgraded)
                progress.Report(new("snapshot", 0.31,
                    $"Unpaywall: trovata versione open access di \"{c.Title}\""));
            return candidate;
        }));
        return [.. resolved];
    }

    private async Task<List<SourceRecord>> SnapshotAsync(
        List<SourceCandidate> selected, string paperDir, string language,
        IProgress<JobProgress> progress, CancellationToken ct)
    {
        var referencesDir = Path.Combine(paperDir, "references");
        // Global concurrency cap; per-host spacing (incl. arXiv's 3s) lives in PoliteHttpClient.
        var gate = new SemaphoreSlim(4);

        var tasks = selected.Select(async (candidate, i) =>
        {
            var index = i + 1;
            await gate.WaitAsync(ct);
            try
            {
                var record = await snapshots.FetchAsync(candidate, index, referencesDir, language, ct);
                progress.Report(new("snapshot", 0.40,
                    record.DownloadOk
                        ? $"Scaricata [{index}] {candidate.Title}"
                        : $"Fallita [{index}] {candidate.Title}: {record.Error}"));
                return record;
            }
            finally
            {
                gate.Release();
            }
        });

        var records = (await Task.WhenAll(tasks)).OrderBy(r => r.Index).ToList();
        return Recompact(records, referencesDir);
    }

    /// <summary>Renumbers records so successful downloads occupy indices 1..K (failed ones follow):
    /// the LLM can never cite a missing source. Renames snapshot files to match.</summary>
    private static List<SourceRecord> Recompact(List<SourceRecord> records, string referencesDir)
    {
        var ordered = records.Where(r => r.DownloadOk).Concat(records.Where(r => !r.DownloadOk)).ToList();
        var result = new List<SourceRecord>(ordered.Count);

        for (var i = 0; i < ordered.Count; i++)
        {
            var record = ordered[i];
            var newIndex = i + 1;
            if (record.Index != newIndex && record is { DownloadOk: true, LocalFile: not null })
            {
                var oldName = Path.GetFileName(record.LocalFile);
                var newName = $"{newIndex:00}{oldName[2..]}";
                File.Move(Path.Combine(referencesDir, oldName), Path.Combine(referencesDir, newName));
                record = record with { LocalFile = $"references/{newName}" };
            }
            result.Add(record with { Index = newIndex });
        }
        return result;
    }

    private static string SafeExcerpt(SourceRecord record, string paperDir, int budget)
    {
        try
        {
            if (record.LocalFile is null)
                return ExcerptExtractor.Truncate(record.Candidate.Summary, budget);
            var text = ExcerptExtractor.Extract(
                Path.Combine(paperDir, record.LocalFile.Replace('/', Path.DirectorySeparatorChar)),
                record.Candidate.Media);
            return text.Trim().Length > 0
                ? ExcerptExtractor.Truncate(text, budget)
                : ExcerptExtractor.Truncate(record.Candidate.Summary, budget);
        }
        catch
        {
            // unreadable snapshot (e.g. scanned PDF) -> abstract
            return ExcerptExtractor.Truncate(record.Candidate.Summary, budget);
        }
    }

    private static PaperDocument Sanitize(PaperDocument paper, HashSet<int> validIndices) =>
        paper with { CitedSources = paper.CitedSources.Where(validIndices.Contains).Distinct().Order().ToList() };

    private static string NormalizeTitle(string title) =>
        new(title.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
}
