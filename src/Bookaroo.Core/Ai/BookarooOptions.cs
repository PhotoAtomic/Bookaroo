namespace Bookaroo.Core.Ai;

/// <summary>Bound from the "Bookaroo" configuration section.</summary>
public sealed class BookarooOptions
{
    public string DefaultProvider { get; set; } = "anthropic";
    public string AnthropicModel { get; set; } = "claude-opus-4-8";
    public string OpenAiModel { get; set; } = "gpt-4o";
    public string OllamaModel { get; set; } = "llama3.1";
    public string OllamaHost { get; set; } = "http://localhost:11434";

    /// <summary>Azure AI Foundry resource name (the "&lt;resource&gt;" in
    /// https://&lt;resource&gt;.services.ai.azure.com/anthropic/v1). Set via user secrets.</summary>
    public string FoundryResource { get; set; } = "";
    /// <summary>Azure AI Foundry x-api-key. Set via user secrets, never in appsettings.</summary>
    public string FoundryApiKey { get; set; } = "";
    public string FoundryModel { get; set; } = "claude-opus-4-8";

    public int MaxOutputTokens { get; set; } = 16000;
    public string DefaultLanguage { get; set; } = "it";
    public int DefaultPages { get; set; } = 2;

    public int MaxCandidateSources { get; set; } = 30;
    /// <summary>Sources downloaded and cited (full-strength providers).</summary>
    public int MaxSelectedSources { get; set; } = 6;
    /// <summary>Sources for small local models (Ollama).</summary>
    public int MaxSelectedSourcesLite { get; set; } = 4;
    public int PerSourceCharBudget { get; set; } = 12_000;
    public int PerSourceCharBudgetLite { get; set; } = 5_000;

    public string PapersDirectory { get; set; } = "papers";
    /// <summary>Sent to Crossref and Unpaywall (polite pools) and in the User-Agent.</summary>
    public string ContactEmail { get; set; } = "bookaroo@localhost";

    /// <summary>Optional Semantic Scholar Graph API key (free, on request) — avoids the
    /// shared anonymous pool's frequent 429s. Set via user secrets.</summary>
    public string SemanticScholarApiKey { get; set; } = "";
}
