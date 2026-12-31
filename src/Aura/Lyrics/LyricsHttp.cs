namespace Aura;

/// <summary>The service asked for a pause before the next request.</summary>
internal sealed class LyricsLimitException(TimeSpan wait) : Exception("Too many requests")
{
    internal TimeSpan Wait { get; } = wait;
}

/// <summary>The connection that all the lyrics services share.</summary>
/// <param name="handler">Replaces the network in the tests.</param>
internal sealed class LyricsHttp(HttpMessageHandler handler)
{
    private static readonly TimeSpan DefaultWait = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan LongestWait = TimeSpan.FromHours(1);
    private static readonly string UserAgent = "AuraWindows/" + AppUpdate.Current.ToString(3);

    internal static LyricsHttp Shared { get; } =
        new(new HttpClientHandler { AllowAutoRedirect = false });

    private readonly HttpClient _client = new(handler)
    {
        Timeout = TimeSpan.FromSeconds(12),
        MaxResponseContentBufferSize = 4 * 1024 * 1024,
    };

    /// <summary>The text of the reply, or null when the service does not have it.</summary>
    internal async Task<string> ReadAsync(string address, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, address);
        request.Headers.UserAgent.ParseAdd(UserAgent);
        using var response = await _client.SendAsync(request, cancellationToken);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            return null;
        if (response.StatusCode == System.Net.HttpStatusCode.TooManyRequests)
            throw new LyricsLimitException(ReadWait(response.Headers.RetryAfter));
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync(cancellationToken);
    }

    private static TimeSpan ReadWait(System.Net.Http.Headers.RetryConditionHeaderValue header)
    {
        var wait = header?.Delta ?? header?.Date - DateTimeOffset.UtcNow ?? DefaultWait;
        return wait < TimeSpan.Zero ? TimeSpan.Zero
            : wait > LongestWait ? LongestWait
            : wait;
    }
}
