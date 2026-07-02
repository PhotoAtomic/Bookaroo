using Microsoft.Extensions.AI;

namespace Bookaroo.Core.Ai;

public static class StructuredAi
{
    /// <summary>Runs a structured-output chat call, retrying with the validation error
    /// appended to the conversation when the model returns unparsable JSON.</summary>
    public static async Task<T> GetAsync<T>(IChatClient client, string system, string user, CancellationToken ct, int maxAttempts = 3)
        where T : class
    {
        var messages = new List<ChatMessage>
        {
            new(ChatRole.System, system),
            new(ChatRole.User, user),
        };

        for (var attempt = 1; ; attempt++)
        {
            var response = await client.GetResponseAsync<T>(messages, cancellationToken: ct);
            if (response.TryGetResult(out var value))
                return value;

            if (attempt >= maxAttempts)
                throw new InvalidOperationException(
                    $"The AI provider failed to return valid structured JSON for {typeof(T).Name} after {maxAttempts} attempts.");

            messages.Add(new ChatMessage(ChatRole.Assistant, response.Text));
            messages.Add(new ChatMessage(ChatRole.User,
                "Your previous reply was not valid JSON matching the requested schema. Reply again with ONLY the valid JSON object."));
        }
    }
}
