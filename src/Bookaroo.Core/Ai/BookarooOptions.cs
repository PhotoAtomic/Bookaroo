namespace Bookaroo.Core.Ai;

/// <summary>Bound from the "Bookaroo" configuration section.</summary>
public sealed class BookarooOptions
{
    public string DefaultProvider { get; set; } = "anthropic";
    public string AnthropicModel { get; set; } = "claude-opus-4-8";
    public string OpenAiModel { get; set; } = "gpt-4o";
    public string OllamaModel { get; set; } = "llama3.1";
    public string OllamaHost { get; set; } = "http://localhost:11434";

    public int MaxOutputTokens { get; set; } = 64000;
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
    /// <summary>Sent to Crossref (polite pool) and in the User-Agent.</summary>
    public string ContactEmail { get; set; } = "bookaroo@localhost";
}
