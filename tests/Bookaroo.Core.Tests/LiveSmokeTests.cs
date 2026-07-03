using Bookaroo.Core.Ai;
using Bookaroo.Core.Models;
using Bookaroo.Core.Pipeline;
using Bookaroo.Core.Sources;

namespace Bookaroo.Core.Tests;

/// <summary>
/// Real-network smoke test (free APIs + real downloads, fake LLM).
/// Excluded from the normal run: dotnet test --filter Category!=Live
/// Run explicitly with:      dotnet test --filter Category=Live
/// </summary>
[Trait("Category", "Live")]
public class LiveSmokeTests
{
    private static ChatClientFactory? FoundryFactory()
    {
        var resource = Environment.GetEnvironmentVariable("BOOKAROO_FOUNDRY_RESOURCE");
        var key = Environment.GetEnvironmentVariable("BOOKAROO_FOUNDRY_KEY");
        return resource is null || key is null
            ? null
            : new ChatClientFactory(new BookarooOptions { FoundryResource = resource, FoundryApiKey = key, MaxOutputTokens = 2048 });
    }

    [Fact]
    public async Task Foundry_StructuredOutputCall_Works()
    {
        if (FoundryFactory() is not { } factory)
            return; // credentials not provided in this environment

        using var client = factory.Create("foundry");
        var selection = await StructuredAi.GetAsync<SourceSelection>(client,
            "You select sources and answer with structured JSON.",
            "Candidates: 1. A relevant paper 2. An off-topic blog post 3. A relevant encyclopedia entry. " +
            "Select the two relevant ones.",
            default);

        Assert.Equal([1, 3], selection.Selected.Order());
    }

    [Fact]
    public async Task Foundry_SearchPlan_ProducesCleanEnglishKeywords()
    {
        if (FoundryFactory() is not { } factory)
            return;

        using var client = factory.Create("foundry");
        var (system, user) = Prompts.SearchPlan(
            "spiking neural network: teoria e costruzione di un semplice prototipo in .net", "it");
        var plan = await StructuredAi.GetAsync<SearchPlan>(client, system, user, default);

        Assert.InRange(plan.Queries.Count, 1, 3);
        Assert.All(plan.Queries, q =>
        {
            Assert.DoesNotContain(':', q);          // no field-query syntax
            Assert.True(q.Split(' ').Length <= 6);  // short keyword queries
        });
        // the core concept must survive; incidental implementation detail should be dropped
        Assert.Contains(plan.Queries, q => q.Contains("spiking", StringComparison.OrdinalIgnoreCase)
                                        || q.Contains("neuromorphic", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(plan.Queries, q => q.Contains(".net", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task RealSearchAndSnapshot_FakeLlm_ProducesPaper()
    {
        // Provider override for a fully-real run, e.g. BOOKAROO_LIVE_PROVIDER=foundry
        // (with BOOKAROO_FOUNDRY_RESOURCE / BOOKAROO_FOUNDRY_KEY set).
        var provider = Environment.GetEnvironmentVariable("BOOKAROO_LIVE_PROVIDER") ?? "fake";
        // Set BOOKAROO_LIVE_OUTPUT to keep the generated paper (e.g. the web app's papers folder).
        var keepOutput = Environment.GetEnvironmentVariable("BOOKAROO_LIVE_OUTPUT");
        var papersDir = keepOutput ?? Path.Combine(Path.GetTempPath(), $"bookaroo-live-{Guid.NewGuid():N}");
        var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = true })
        {
            Timeout = TimeSpan.FromSeconds(30),
        };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Bookaroo/0.1");
        http.DefaultRequestHeaders.UserAgent.ParseAdd("(local-research-tool; bookaroo@localhost)");
        var polite = new PoliteHttpClient(http);

        try
        {
            var options = new BookarooOptions
            {
                PapersDirectory = papersDir,
                FoundryResource = Environment.GetEnvironmentVariable("BOOKAROO_FOUNDRY_RESOURCE") ?? "",
                FoundryApiKey = Environment.GetEnvironmentVariable("BOOKAROO_FOUNDRY_KEY") ?? "",
            };
            var generator = new PaperGenerator(
                [
                    new ArxivProvider(polite),
                    new WikipediaProvider(polite),
                    new SemanticScholarProvider(polite),
                    new CrossrefProvider(polite, options.ContactEmail),
                    new GutenbergProvider(polite),
                ],
                new SnapshotService(polite),
                new UnpaywallResolver(polite, options.ContactEmail),
                new ChatClientFactory(options),
                options);

            var log = new List<string>();
            var progress = new Progress<JobProgress>(p => { if (p.LogLine is not null) lock (log) log.Add(p.LogLine); });

            var result = await generator.GenerateAsync(
                new GenerationRequest { Topic = "photosynthesis", Language = "it", Provider = provider },
                progress, CancellationToken.None);

            var dir = Path.Combine(papersDir, result.Slug);
            Assert.True(File.Exists(Path.Combine(dir, "paper.pdf")), "paper.pdf missing\n" + string.Join('\n', log));
            Assert.Contains(result.Sources, s => s.DownloadOk);
        }
        finally
        {
            http.Dispose();
            if (keepOutput is null && Directory.Exists(papersDir))
                Directory.Delete(papersDir, recursive: true);
        }
    }
}
