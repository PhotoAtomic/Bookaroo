using System.Collections.Concurrent;
using System.Net;

namespace Bookaroo.Core.Sources;

/// <summary>
/// A well-behaved HTTP front for the free services Bookaroo relies on. Per host it
/// serializes requests and enforces a soft minimum interval; transient failures
/// (429/5xx) are retried with exponential backoff honoring Retry-After.
/// All outbound traffic to source APIs and downloads must go through this class.
/// </summary>
public sealed class PoliteHttpClient(HttpClient http)
{
    private sealed class HostGate(TimeSpan interval)
    {
        public SemaphoreSlim Gate { get; } = new(1, 1);
        public TimeSpan Interval { get; } = interval;
        public DateTimeOffset LastRequestAt { get; set; } = DateTimeOffset.MinValue;
    }

    /// <summary>Soft, deliberately generous spacing per service (matched by host suffix).</summary>
    private static readonly (string HostSuffix, TimeSpan Interval)[] KnownHosts =
    [
        ("arxiv.org", TimeSpan.FromSeconds(3)),           // arXiv asks for ~1 req / 3s
        ("semanticscholar.org", TimeSpan.FromSeconds(3)), // keyed limit is 1 req/s; stay well under
        ("crossref.org", TimeSpan.FromSeconds(1.5)),
        ("gutendex.com", TimeSpan.FromSeconds(1.5)),
        ("gutenberg.org", TimeSpan.FromSeconds(1.5)),
        ("unpaywall.org", TimeSpan.FromSeconds(1)),
        ("wikipedia.org", TimeSpan.FromSeconds(0.5)),
    ];

    private static readonly TimeSpan DefaultInterval = TimeSpan.FromSeconds(1);
    private const int MaxAttempts = 4;

    private readonly ConcurrentDictionary<string, HostGate> _gates = new();

    public async Task<string> GetStringAsync(string url, CancellationToken ct, Action<HttpRequestMessage>? configureRequest = null)
    {
        using var response = await GetAsync(url, ct, configureRequest: configureRequest);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync(ct);
    }

    /// <summary>Returns the response after politeness gating and transient-failure retries.
    /// Non-success statuses that aren't transient (or exhausted retries) are returned, not thrown.</summary>
    public async Task<HttpResponseMessage> GetAsync(
        string url, CancellationToken ct,
        HttpCompletionOption completion = HttpCompletionOption.ResponseContentRead,
        Action<HttpRequestMessage>? configureRequest = null)
    {
        var uri = new Uri(url);
        var gate = GateFor(uri);

        for (var attempt = 1; ; attempt++)
        {
            HttpResponseMessage response;
            await gate.Gate.WaitAsync(ct);
            try
            {
                var wait = gate.LastRequestAt + gate.Interval - DateTimeOffset.Now;
                if (wait > TimeSpan.Zero)
                    await Task.Delay(wait, ct);

                using var request = new HttpRequestMessage(HttpMethod.Get, uri);
                configureRequest?.Invoke(request);
                response = await http.SendAsync(request, completion, ct);
            }
            finally
            {
                gate.LastRequestAt = DateTimeOffset.Now;
                gate.Gate.Release();
            }

            if (!IsTransient(response.StatusCode) || attempt >= MaxAttempts)
                return response;

            // exponential backoff with jitter: ~1.5s, 3s, 6s (or what Retry-After asks)
            var delay = response.Headers.RetryAfter?.Delta
                ?? TimeSpan.FromSeconds(1.5 * Math.Pow(2, attempt - 1))
                   + TimeSpan.FromMilliseconds(Random.Shared.Next(0, 500));
            response.Dispose();
            await Task.Delay(delay, ct);
        }
    }

    private static bool IsTransient(HttpStatusCode status) => status is
        HttpStatusCode.TooManyRequests or
        HttpStatusCode.InternalServerError or
        HttpStatusCode.BadGateway or
        HttpStatusCode.ServiceUnavailable or
        HttpStatusCode.GatewayTimeout;

    private HostGate GateFor(Uri uri)
    {
        foreach (var (suffix, interval) in KnownHosts)
        {
            if (uri.Host.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                return _gates.GetOrAdd(suffix, _ => new HostGate(interval));
        }
        return _gates.GetOrAdd(uri.Host.ToLowerInvariant(), _ => new HostGate(DefaultInterval));
    }
}
