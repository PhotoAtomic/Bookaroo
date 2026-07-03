using Bookaroo.Core.Ai;

namespace Bookaroo.Core.Tests;

public class PromptsTests
{
    private const string Thesis = "Le reti spiking consumano meno energia delle reti dense a parità di accuratezza.";

    [Fact]
    public void SearchPlan_ThesisMode_AsksForClaimDecomposition()
    {
        var (_, user) = Prompts.SearchPlan("reti spiking", "it", Thesis);
        Assert.Contains(Thesis, user);
        Assert.Contains("Decompose the thesis", user);
        Assert.Contains("support OR contradict", user);
    }

    [Fact]
    public void Selection_ThesisMode_ValuesEvidenceForAndAgainst()
    {
        var (_, user) = Prompts.Selection("reti spiking", "it", Fixtures.Sources().Select(s => s.Candidate).ToList(), 3, Thesis);
        Assert.Contains(Thesis, user);
        Assert.Contains("FOR and AGAINST", user);
    }

    [Fact]
    public void Synthesis_ThesisMode_RequiresImpartialVerdict()
    {
        var sources = Fixtures.Sources().Select(s => (s, "excerpt")).ToList();
        var (system, user) = Prompts.Synthesis("reti spiking", "it", 2, sources, Thesis);

        Assert.Contains("intellectually honest", system);
        Assert.Contains(Thesis, user);
        Assert.Contains("verdict", user);
        Assert.Contains("contradicted", user);
    }

    [Fact]
    public void Synthesis_TopicMode_HasNoVerdictInstructions()
    {
        var sources = Fixtures.Sources().Select(s => (s, "excerpt")).ToList();
        var (system, user) = Prompts.Synthesis("reti spiking", "it", 2, sources);

        Assert.DoesNotContain("verdict", user);
        Assert.DoesNotContain("thesis", system, StringComparison.OrdinalIgnoreCase);
    }
}
