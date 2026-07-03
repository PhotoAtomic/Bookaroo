using Bookaroo.Core.Models;
using Bookaroo.Core.Sources;
using RichardSzalay.MockHttp;

namespace Bookaroo.Core.Tests;

public class UnpaywallResolverTests
{
    private static SourceCandidate Candidate(string? doi = "10.1234/abc", string? downloadUrl = null) => new()
    {
        Id = doi ?? "x",
        SourceType = SourceType.Crossref,
        Title = "A paywalled study",
        Url = "https://doi.org/10.1234/abc",
        Doi = doi,
        DownloadUrl = downloadUrl,
        Media = MediaType.Html,
    };

    [Fact]
    public async Task Resolve_UpgradesToOaPdfWhenAvailable()
    {
        var mock = new MockHttpMessageHandler();
        mock.When("https://api.unpaywall.org/v2/*")
            .WithQueryString("email", "test@test.dev")
            .Respond("application/json", """
                {"doi":"10.1234/abc","is_oa":true,
                 "best_oa_location":{"url":"https://repo.edu/abc","url_for_pdf":"https://repo.edu/abc.pdf"}}
                """);

        var (resolved, upgraded) = await new UnpaywallResolver(mock.ToHttpClient(), "test@test.dev")
            .ResolveAsync(Candidate(), default);

        Assert.True(upgraded);
        Assert.Equal("https://repo.edu/abc.pdf", resolved.DownloadUrl);
        Assert.Equal(MediaType.Pdf, resolved.Media);
        Assert.Equal("https://doi.org/10.1234/abc", resolved.Url); // bibliography URL unchanged
    }

    [Fact]
    public async Task Resolve_UsesOaLandingPageWhenNoPdf()
    {
        var mock = new MockHttpMessageHandler();
        mock.When("https://api.unpaywall.org/v2/*")
            .Respond("application/json", """
                {"doi":"10.1234/abc","is_oa":true,
                 "best_oa_location":{"url":"https://repo.edu/abc","url_for_pdf":null}}
                """);

        var (resolved, upgraded) = await new UnpaywallResolver(mock.ToHttpClient(), "test@test.dev")
            .ResolveAsync(Candidate(), default);

        Assert.True(upgraded);
        Assert.Equal("https://repo.edu/abc", resolved.DownloadUrl);
        Assert.Equal(MediaType.Html, resolved.Media);
    }

    [Fact]
    public async Task Resolve_LeavesCandidateUntouchedWhenNotOpenAccess()
    {
        var mock = new MockHttpMessageHandler();
        mock.When("https://api.unpaywall.org/v2/*")
            .Respond("application/json", """{"doi":"10.1234/abc","is_oa":false,"best_oa_location":null}""");

        var (resolved, upgraded) = await new UnpaywallResolver(mock.ToHttpClient(), "test@test.dev")
            .ResolveAsync(Candidate(), default);

        Assert.False(upgraded);
        Assert.Null(resolved.DownloadUrl);
    }

    [Fact]
    public async Task Resolve_SurvivesUnknownDoiAnd404()
    {
        var mock = new MockHttpMessageHandler();
        mock.When("https://api.unpaywall.org/v2/*").Respond(System.Net.HttpStatusCode.NotFound);

        var (resolved, upgraded) = await new UnpaywallResolver(mock.ToHttpClient(), "test@test.dev")
            .ResolveAsync(Candidate(), default);

        Assert.False(upgraded);
        Assert.Null(resolved.DownloadUrl);
    }

    [Fact]
    public async Task Resolve_SkipsCandidatesWithoutDoiOrWithDownload()
    {
        var mock = new MockHttpMessageHandler(); // no expectations: any request would fail the test
        var resolver = new UnpaywallResolver(mock.ToHttpClient(), "test@test.dev");

        var (noDoi, upgraded1) = await resolver.ResolveAsync(Candidate(doi: null), default);
        var (hasPdf, upgraded2) = await resolver.ResolveAsync(Candidate(downloadUrl: "https://x/y.pdf"), default);

        Assert.False(upgraded1);
        Assert.False(upgraded2);
        Assert.Null(noDoi.DownloadUrl);
        Assert.Equal("https://x/y.pdf", hasPdf.DownloadUrl);
    }
}
