using Bookaroo.Core.Ai;
using Bookaroo.Core.Models;

namespace Bookaroo.Core.Tests;

public class StructuredAiTests
{
    [Fact]
    public async Task FakeClient_AnswersSelectionCall()
    {
        using var client = new FakeChatClient();
        var selection = await StructuredAi.GetAsync<SourceSelection>(client, "sys", "pick sources", default);
        Assert.Equal([1, 2, 3], selection.Selected);
    }

    [Fact]
    public async Task FakeClient_AnswersSynthesisCall()
    {
        using var client = new FakeChatClient();
        var paper = await StructuredAi.GetAsync<PaperDocument>(client, "sys", "write the paper", default);

        Assert.NotEmpty(paper.Title);
        Assert.NotEmpty(paper.Abstract);
        Assert.True(paper.Sections.Count >= 2);
        Assert.Equal([1, 2, 3], paper.CitedSources);
        Assert.Contains("[1]", paper.Sections[0].Content);
    }
}
