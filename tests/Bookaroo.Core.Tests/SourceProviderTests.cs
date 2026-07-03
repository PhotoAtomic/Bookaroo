using Bookaroo.Core.Models;
using Bookaroo.Core.Sources;
using RichardSzalay.MockHttp;

namespace Bookaroo.Core.Tests;

public class SourceProviderTests
{
    [Fact]
    public async Task Arxiv_ParsesAtomFeed()
    {
        const string atom = """
            <?xml version="1.0" encoding="UTF-8"?>
            <feed xmlns="http://www.w3.org/2005/Atom">
              <entry>
                <id>http://arxiv.org/abs/2101.00001v2</id>
                <title>Quantum  entanglement
                  explained</title>
                <summary>A survey of entanglement.</summary>
                <published>2021-01-01T00:00:00Z</published>
                <author><name>Alice Rossi</name></author>
                <author><name>Bob Bianchi</name></author>
              </entry>
            </feed>
            """;
        var mock = new MockHttpMessageHandler();
        mock.When("https://export.arxiv.org/api/query*").Respond("application/atom+xml", atom);

        var results = await new ArxivProvider(mock.ToHttpClient()).SearchAsync("entanglement", "it", 5, default);

        var c = Assert.Single(results);
        Assert.Equal("2101.00001v2", c.Id);
        Assert.Equal("Quantum entanglement explained", c.Title); // whitespace normalized
        Assert.Equal(["Alice Rossi", "Bob Bianchi"], c.Authors);
        Assert.Equal(2021, c.Year);
        Assert.Equal("https://arxiv.org/pdf/2101.00001v2", c.DownloadUrl);
        Assert.Equal(MediaType.Pdf, c.Media);
    }

    [Fact]
    public async Task Arxiv_StripsPunctuationFromQuery()
    {
        var mock = new MockHttpMessageHandler();
        // colons and other punctuation must not reach the search_query as syntax
        mock.Expect("https://export.arxiv.org/api/query")
            .WithQueryString("search_query", "all:spiking neural network teoria prototipo in NET")
            .WithQueryString("max_results", "5")
            .Respond("application/atom+xml", "<feed xmlns=\"http://www.w3.org/2005/Atom\"></feed>");

        await new ArxivProvider(mock.ToHttpClient())
            .SearchAsync("spiking neural network: teoria, prototipo in .NET", "it", 5, default);

        mock.VerifyNoOutstandingExpectation();
    }

    [Fact]
    public async Task SemanticScholar_RetriesOn429ThenSucceeds()
    {
        var mock = new MockHttpMessageHandler();
        mock.Expect("https://api.semanticscholar.org/graph/v1/paper/search*")
            .Respond(System.Net.HttpStatusCode.TooManyRequests);
        mock.Expect("https://api.semanticscholar.org/graph/v1/paper/search*")
            .Respond("application/json", """{"data":[{"paperId":"x","title":"T","url":"https://s2/x","authors":[]}]}""");

        var results = await new SemanticScholarProvider(mock.ToHttpClient()).SearchAsync("q", "it", 5, default);

        Assert.Single(results);
        mock.VerifyNoOutstandingExpectation();
    }

    [Fact]
    public async Task SemanticScholar_SpacesConcurrentRequestsByAtLeastOneSecond()
    {
        var requestTimes = new List<DateTimeOffset>();
        var mock = new MockHttpMessageHandler();
        mock.When("https://api.semanticscholar.org/graph/v1/paper/search*")
            .Respond(_ =>
            {
                lock (requestTimes) requestTimes.Add(DateTimeOffset.Now);
                return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
                {
                    Content = new StringContent("""{"data":[]}""", System.Text.Encoding.UTF8, "application/json"),
                };
            });

        var provider = new SemanticScholarProvider(mock.ToHttpClient(), "s2-key");
        await Task.WhenAll(
            provider.SearchAsync("query one", "it", 5, default),
            provider.SearchAsync("query two", "it", 5, default),
            provider.SearchAsync("query three", "it", 5, default));

        Assert.Equal(3, requestTimes.Count);
        var ordered = requestTimes.Order().ToList();
        for (var i = 1; i < ordered.Count; i++)
            Assert.True(ordered[i] - ordered[i - 1] >= TimeSpan.FromSeconds(1),
                $"requests {i - 1} and {i} were only {(ordered[i] - ordered[i - 1]).TotalMilliseconds:F0}ms apart");
    }

    [Fact]
    public async Task SemanticScholar_SendsApiKeyHeaderWhenConfigured()
    {
        var mock = new MockHttpMessageHandler();
        mock.Expect("https://api.semanticscholar.org/graph/v1/paper/search*")
            .WithHeaders("x-api-key", "s2-key")
            .Respond("application/json", """{"data":[]}""");

        await new SemanticScholarProvider(mock.ToHttpClient(), "s2-key").SearchAsync("q", "it", 5, default);

        mock.VerifyNoOutstandingExpectation();
    }

    [Fact]
    public async Task Wikipedia_SearchesRequestLanguageAndEnglish()
    {
        var mock = new MockHttpMessageHandler();
        mock.When("https://it.wikipedia.org/w/rest.php/v1/search/page*")
            .Respond("application/json", """{"pages":[{"id":1,"title":"Entanglement quantistico","description":"fenomeno quantistico"}]}""");
        mock.When("https://en.wikipedia.org/w/rest.php/v1/search/page*")
            .Respond("application/json", """{"pages":[{"id":2,"title":"Quantum entanglement","description":"physical phenomenon"}]}""");

        var results = await new WikipediaProvider(mock.ToHttpClient()).SearchAsync("entanglement", "it", 4, default);

        Assert.Equal(2, results.Count);
        Assert.Contains(results, c => c.Url == "https://it.wikipedia.org/wiki/Entanglement_quantistico");
        Assert.All(results, c => Assert.StartsWith("https://", c.DownloadUrl!));
        Assert.All(results, c => Assert.Contains("/api/rest_v1/page/html/", c.DownloadUrl!));
    }

    [Fact]
    public async Task SemanticScholar_UsesOpenAccessPdfWhenAvailable()
    {
        var mock = new MockHttpMessageHandler();
        mock.When("https://api.semanticscholar.org/graph/v1/paper/search*")
            .Respond("application/json", """
                {"data":[
                  {"paperId":"abc","title":"Paper A","abstract":"About A","year":2020,
                   "url":"https://www.semanticscholar.org/paper/abc",
                   "authors":[{"name":"C. Verdi"}],
                   "openAccessPdf":{"url":"https://host/a.pdf"}},
                  {"paperId":"def","title":"Paper B","abstract":null,"year":null,
                   "url":"https://www.semanticscholar.org/paper/def",
                   "authors":[],"openAccessPdf":null}
                ]}
                """);

        var results = await new SemanticScholarProvider(mock.ToHttpClient()).SearchAsync("q", "it", 5, default);

        Assert.Equal(2, results.Count);
        Assert.Equal(MediaType.Pdf, results[0].Media);
        Assert.Equal("https://host/a.pdf", results[0].DownloadUrl);
        Assert.Equal(MediaType.Html, results[1].Media);
        Assert.Null(results[1].DownloadUrl);
    }

    [Fact]
    public async Task Crossref_ParsesItemsAndStripsJatsAbstract()
    {
        var mock = new MockHttpMessageHandler();
        mock.When("https://api.crossref.org/works*")
            .Respond("application/json", """
                {"message":{"items":[
                  {"DOI":"10.1/x","title":["A study"],"URL":"https://pub/x",
                   "author":[{"given":"Jane","family":"Doe"}],
                   "issued":{"date-parts":[[1999,5]]},
                   "abstract":"<jats:p>Some <jats:italic>text</jats:italic></jats:p>"}
                ]}}
                """);

        var results = await new CrossrefProvider(mock.ToHttpClient(), "test@test.dev").SearchAsync("q", "en", 5, default);

        var c = Assert.Single(results);
        Assert.Equal("https://doi.org/10.1/x", c.Url);
        Assert.Equal(["Jane Doe"], c.Authors);
        Assert.Equal(1999, c.Year);
        Assert.DoesNotContain("<", c.Summary);
        Assert.Contains("Some", c.Summary);
    }

    [Fact]
    public async Task Gutenberg_PicksPlainTextFormat()
    {
        var mock = new MockHttpMessageHandler();
        mock.When("https://gutendex.com/books*")
            .Respond("application/json", """
                {"results":[
                  {"id":42,"title":"Opticks","authors":[{"name":"Newton, Isaac"}],
                   "formats":{"text/html":"https://g.org/42.html",
                              "text/plain; charset=utf-8":"https://g.org/42.txt"}}
                ]}
                """);

        var results = await new GutenbergProvider(mock.ToHttpClient()).SearchAsync("opticks", "en", 5, default);

        var c = Assert.Single(results);
        Assert.Equal("https://g.org/42.txt", c.DownloadUrl);
        Assert.Equal(MediaType.Text, c.Media);
        Assert.Equal("https://www.gutenberg.org/ebooks/42", c.Url);
    }
}
