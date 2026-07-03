using System.Runtime.CompilerServices;
using Microsoft.Extensions.AI;

namespace Bookaroo.Core.Ai;

/// <summary>Deterministic offline provider for tests and development: answers the selection
/// call with the first indices and the synthesis call with a canned Italian paper.</summary>
public sealed class FakeChatClient : IChatClient
{
    private const string SearchPlanJson = """{"queries":["test topic"]}""";
    private const string SelectionJson = """{"selected":[1,2,3]}""";

    private const string PaperJson = """
        {
          "title": "Paper di prova generato offline",
          "abstract": "Questo documento è stato generato dal provider fake di Bookaroo per verificare l'intera pipeline senza chiamate a modelli reali. Il contenuto è fisso e serve solo a validare struttura, citazioni e resa tipografica del PDF.",
          "sections": [
            {
              "heading": "Introduzione",
              "content": "Questa sezione introduce l'argomento richiesto e cita la prima fonte disponibile [1].\n\nUn secondo paragrafo cita un'altra fonte [2] per verificare i link interni."
            },
            {
              "heading": "Approfondimento",
              "content": "Il provider fake produce sempre lo stesso testo, indipendentemente dall'argomento [1][3]."
            }
          ],
          "conclusions": "La pipeline funziona end-to-end se questo PDF è stato generato correttamente [2].",
          "citedSources": [1, 2, 3]
        }
        """;

    public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        var schema = (options?.ResponseFormat as ChatResponseFormatJson)?.Schema?.ToString() ?? "";
        var json = schema switch
        {
            _ when schema.Contains("queries", StringComparison.OrdinalIgnoreCase) => SearchPlanJson,
            _ when schema.Contains("selected", StringComparison.OrdinalIgnoreCase) => SelectionJson,
            _ => PaperJson,
        };
        return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, json)));
    }

    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var response = await GetResponseAsync(messages, options, cancellationToken);
        yield return new ChatResponseUpdate(ChatRole.Assistant, response.Text);
    }

    public object? GetService(Type serviceType, object? serviceKey = null) => null;

    public void Dispose()
    {
    }
}
