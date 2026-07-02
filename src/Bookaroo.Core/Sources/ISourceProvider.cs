using Bookaroo.Core.Models;

namespace Bookaroo.Core.Sources;

public interface ISourceProvider
{
    string Name { get; }

    /// <summary>Metadata search only — no downloads. Implementations should not throw for
    /// "no results"; the pipeline wraps each call in try/catch for transport failures.</summary>
    Task<IReadOnlyList<SourceCandidate>> SearchAsync(string query, string language, int limit, CancellationToken ct);
}
