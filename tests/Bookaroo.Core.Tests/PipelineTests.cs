using Bookaroo.Core.Ai;
using Bookaroo.Core.Models;
using Bookaroo.Core.Pipeline;
using Bookaroo.Core.Sources;
using RichardSzalay.MockHttp;

namespace Bookaroo.Core.Tests;

public class PipelineTests : IDisposable
{
    private readonly string _papersDir = Path.Combine(Path.GetTempPath(), $"bookaroo-papers-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_papersDir))
            Directory.Delete(_papersDir, recursive: true);
    }

    [Fact]
    public async Task GenerateAsync_FakeProvider_ProducesCompletePaperFolder()
    {
        var mock = new MockHttpMessageHandler();

        // -- search endpoints --
        mock.When("https://export.arxiv.org/api/query*").Respond("application/atom+xml", """
            <?xml version="1.0" encoding="UTF-8"?>
            <feed xmlns="http://www.w3.org/2005/Atom">
              <entry>
                <id>http://arxiv.org/abs/1234.5678</id>
                <title>Fake arXiv paper</title>
                <summary>An abstract about the topic.</summary>
                <published>2020-01-01T00:00:00Z</published>
                <author><name>A. Autore</name></author>
              </entry>
            </feed>
            """);
        mock.When("https://it.wikipedia.org/w/rest.php/v1/search/page*")
            .Respond("application/json", """{"pages":[{"id":1,"title":"Voce italiana","description":"desc it"}]}""");
        mock.When("https://en.wikipedia.org/w/rest.php/v1/search/page*")
            .Respond("application/json", """{"pages":[{"id":2,"title":"English entry","description":"desc en"}]}""");

        // -- snapshot endpoints --
        mock.When("https://arxiv.org/pdf/*").Respond("application/pdf",
            new MemoryStream("%PDF-1.4 fake pdf content"u8.ToArray()));
        mock.When("https://it.wikipedia.org/api/rest_v1/page/html/*")
            .Respond("text/html", "<html><body><p>Contenuto della voce italiana.</p><script>evil()</script></body></html>");
        mock.When("https://en.wikipedia.org/api/rest_v1/page/html/*")
            .Respond("text/html", "<html><body><p>Content of the English entry.</p></body></html>");

        var http = mock.Polite();
        var options = new BookarooOptions { PapersDirectory = _papersDir };
        var generator = new PaperGenerator(
            [new ArxivProvider(http), new WikipediaProvider(http)],
            new SnapshotService(http),
            new UnpaywallResolver(http, "test@test.dev"),
            new ChatClientFactory(options),
            options);

        var progressLines = new List<string>();
        var progress = new Progress<JobProgress>(p => { lock (progressLines) progressLines.Add($"{p.Stage} {p.Percent}"); });

        var result = await generator.GenerateAsync(
            new GenerationRequest
            {
                Topic = "argomento di prova",
                Thesis = "Una tesi di prova da valutare con le fonti.", // exercises the evaluation path end-to-end
                Provider = "fake",
            },
            progress, CancellationToken.None);

        var dir = Path.Combine(_papersDir, result.Slug);
        Assert.True(File.Exists(Path.Combine(dir, "paper.pdf")));
        Assert.True(File.Exists(Path.Combine(dir, "paper.json")));
        Assert.True(File.Exists(Path.Combine(dir, "sources.json")));

        // fake selection picks candidates 1..3 -> all three downloaded
        Assert.Equal(3, result.Sources.Count);
        Assert.All(result.Sources, s => Assert.True(s.DownloadOk));
        foreach (var s in result.Sources)
        {
            Assert.NotNull(s.LocalFile);
            Assert.True(File.Exists(Path.Combine(dir, s.LocalFile!.Replace('/', Path.DirectorySeparatorChar))));
        }

        // wikipedia snapshots must be script-free
        var htmlSnapshot = result.Sources.First(s => s.Candidate.SourceType == SourceType.Wikipedia);
        var html = File.ReadAllText(Path.Combine(dir, htmlSnapshot.LocalFile!.Replace('/', Path.DirectorySeparatorChar)));
        Assert.DoesNotContain("<script>", html);
        Assert.Contains("Snapshot Bookaroo", html);

        // no leftover temp dirs
        Assert.Empty(Directory.GetDirectories(_papersDir, ".tmp-*"));

        // catalog sees it
        var catalog = PaperCatalog.Scan(_papersDir);
        var summary = Assert.Single(catalog);
        Assert.True(summary.HasPdf);
        Assert.Equal(result.Slug, summary.Slug);
    }

    [Fact]
    public async Task GenerateAsync_FailedDownloadIsRecordedAndIndicesRecompacted()
    {
        var mock = new MockHttpMessageHandler();
        mock.When("https://export.arxiv.org/api/query*").Respond("application/atom+xml", """
            <?xml version="1.0" encoding="UTF-8"?>
            <feed xmlns="http://www.w3.org/2005/Atom">
              <entry>
                <id>http://arxiv.org/abs/1111.0001</id><title>Broken pdf</title>
                <summary>abstract one</summary><published>2020-01-01T00:00:00Z</published>
              </entry>
            </feed>
            """);
        mock.When("https://it.wikipedia.org/w/rest.php/v1/search/page*")
            .Respond("application/json", """{"pages":[{"id":1,"title":"Voce A","description":"a"},{"id":3,"title":"Voce B","description":"b"}]}""");
        mock.When("https://en.wikipedia.org/w/rest.php/v1/search/page*")
            .Respond("application/json", """{"pages":[]}""");

        // arXiv pdf download fails; wikipedia pages succeed
        mock.When("https://arxiv.org/pdf/*").Respond(System.Net.HttpStatusCode.NotFound);
        mock.When("https://it.wikipedia.org/api/rest_v1/page/html/*")
            .Respond("text/html", "<html><body><p>Testo.</p></body></html>");

        var http = mock.Polite();
        var options = new BookarooOptions { PapersDirectory = _papersDir };
        var generator = new PaperGenerator(
            [new ArxivProvider(http), new WikipediaProvider(http)],
            new SnapshotService(http),
            new UnpaywallResolver(http, "test@test.dev"),
            new ChatClientFactory(options),
            options);

        var result = await generator.GenerateAsync(
            new GenerationRequest { Topic = "test", Provider = "fake" },
            new Progress<JobProgress>(_ => { }), CancellationToken.None);

        Assert.Equal(3, result.Sources.Count);
        var ok = result.Sources.Where(s => s.DownloadOk).ToList();
        var failed = result.Sources.Where(s => !s.DownloadOk).ToList();

        // successful sources are compacted to indices 1..K, the failed one comes after
        Assert.Equal([1, 2], ok.Select(s => s.Index));
        var f = Assert.Single(failed);
        Assert.Equal(3, f.Index);
        Assert.Null(f.LocalFile);
        Assert.NotNull(f.Error);
    }
}
