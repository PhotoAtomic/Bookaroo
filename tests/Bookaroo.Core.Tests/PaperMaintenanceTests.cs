using System.Text.Json;
using Bookaroo.Core.Pipeline;

namespace Bookaroo.Core.Tests;

public class PaperMaintenanceTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"bookaroo-maint-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_dir))
            Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public void RepairEncodings_RewritesAndRerendersOnlyAffectedPapers()
    {
        // a broken paper (literal \u escapes) and a clean one
        var broken = WritePaper("broken", @"{""title"":""Titolo pi\\u00f9 lungo"",""abstract"":""perch\\u00e9 s\\u00ec"",""sections"":[{""heading"":""Intro"",""content"":""testo gi\\u00e0 [1]""}],""conclusions"":""fine [1]"",""citedSources"":[1]}");
        var clean = WritePaper("clean", @"{""title"":""Titolo pulito"",""abstract"":""nessun escape"",""sections"":[{""heading"":""Intro"",""content"":""testo [1]""}],""conclusions"":""fine [1]"",""citedSources"":[1]}");
        var cleanPdfBefore = File.GetLastWriteTimeUtc(Path.Combine(clean, "paper.pdf"));

        var repaired = PaperMaintenance.RepairEncodings(_dir, "it");

        Assert.Equal(1, repaired);

        // broken paper.json is fixed
        var fixedJson = File.ReadAllText(Path.Combine(broken, "paper.json"));
        Assert.DoesNotContain(@"\u00", fixedJson);
        Assert.Contains("più lungo", fixedJson);
        Assert.Contains("perché", fixedJson);

        // its PDF still valid
        var pdf = File.ReadAllBytes(Path.Combine(broken, "paper.pdf"));
        Assert.Equal("%PDF"u8.ToArray(), pdf[..4]);

        // clean paper left untouched (not re-rendered)
        Assert.Equal(cleanPdfBefore, File.GetLastWriteTimeUtc(Path.Combine(clean, "paper.pdf")));
    }

    private string WritePaper(string slug, string paperJson)
    {
        var dir = Path.Combine(_dir, slug);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "paper.json"), paperJson);

        var sources = JsonSerializer.Serialize(Fixtures.Sources(),
            new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
        File.WriteAllText(Path.Combine(dir, "sources.json"), sources);

        // a placeholder existing PDF so we can detect whether it was re-rendered
        File.WriteAllBytes(Path.Combine(dir, "paper.pdf"), "%PDF-1.4 placeholder"u8.ToArray());
        return dir;
    }
}
