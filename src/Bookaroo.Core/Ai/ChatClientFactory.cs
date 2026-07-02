using Anthropic;
using Microsoft.Extensions.AI;
using OllamaSharp;
using OpenAI;

namespace Bookaroo.Core.Ai;

public sealed class ChatClientFactory(BookarooOptions options)
{
    public static readonly string[] KnownProviders = ["anthropic", "openai", "ollama", "fake"];

    public IChatClient Create(string provider) => provider.ToLowerInvariant() switch
    {
        "anthropic" => new AnthropicClient().AsIChatClient(options.AnthropicModel, options.MaxOutputTokens),
        "openai" => new OpenAIClient(RequireEnv("OPENAI_API_KEY", "openai"))
            .GetChatClient(options.OpenAiModel).AsIChatClient(),
        "ollama" => new OllamaApiClient(new Uri(options.OllamaHost), options.OllamaModel),
        "fake" => new FakeChatClient(),
        _ => throw new ArgumentException($"Unknown AI provider '{provider}'. Known: {string.Join(", ", KnownProviders)}"),
    };

    /// <summary>Small local models get fewer sources and shorter excerpts.</summary>
    public bool IsLite(string provider) => provider.Equals("ollama", StringComparison.OrdinalIgnoreCase);

    public int MaxSelectedSources(string provider) =>
        IsLite(provider) ? options.MaxSelectedSourcesLite : options.MaxSelectedSources;

    public int PerSourceCharBudget(string provider) =>
        IsLite(provider) ? options.PerSourceCharBudgetLite : options.PerSourceCharBudget;

    /// <summary>True when the provider can plausibly run (API key present / local daemon assumed).</summary>
    public static bool IsConfigured(string provider) => provider.ToLowerInvariant() switch
    {
        "anthropic" => Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY") is not null,
        "openai" => Environment.GetEnvironmentVariable("OPENAI_API_KEY") is not null,
        _ => true,
    };

    private static string RequireEnv(string name, string provider) =>
        Environment.GetEnvironmentVariable(name)
        ?? throw new InvalidOperationException($"Set the {name} environment variable to use the '{provider}' provider.");
}
