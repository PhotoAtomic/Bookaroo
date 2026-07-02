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
    [Fact]
    public async Task RealSearchAndSnapshot_FakeLlm_ProducesPaper()
    {
        var papersDir = Path.Combine(Path.GetTempPath(), $"bookaroo-live-{Guid.NewGuid():N}");
        var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = true })
        {
            Timeout = TimeSpan.FromSeconds(30),
        };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Bookaroo/0.1");
        http.DefaultRequestHeaders.UserAgent.ParseAdd("(local-research-tool; bookaroo@localhost)");

        try
        {
            var options = new BookarooOptions { PapersDirectory = papersDir };
            var generator = new PaperGenerator(
                [
                    new ArxivProvider(http),
                    new WikipediaProvider(http),
                    new SemanticScholarProvider(http),
                    new CrossrefProvider(http, options.ContactEmail),
                    new GutenbergProvider(http),
                ],
                new SnapshotService(http),
                new ChatClientFactory(options),
                options);

            var log = new List<string>();
            var progress = new Progress<JobProgress>(p => { if (p.LogLine is not null) lock (log) log.Add(p.LogLine); });

            var result = await generator.GenerateAsync(
                new GenerationRequest { Topic = "photosynthesis", Language = "it", Provider = "fake" },
                progress, CancellationToken.None);

            var dir = Path.Combine(papersDir, result.Slug);
            Assert.True(File.Exists(Path.Combine(dir, "paper.pdf")), "paper.pdf missing\n" + string.Join('\n', log));
            Assert.Contains(result.Sources, s => s.DownloadOk);
        }
        finally
        {
            http.Dispose();
            if (Directory.Exists(papersDir))
                Directory.Delete(papersDir, recursive: true);
        }
    }
}
