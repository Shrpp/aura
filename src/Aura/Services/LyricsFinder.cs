namespace Aura;

/// <summary>
/// Asks the services one after another and stops at the first lyrics that follow the music. Text
/// without timings is kept in case nobody has anything better.
/// </summary>
/// <param name="providers">In order of preference.</param>
internal sealed class LyricsFinder(
    IReadOnlyList<ILyricsProvider> providers,
    TimeSpan? providerTimeout = null,
    TimeSpan? totalTimeout = null
)
{
    internal const int MaxRemembered = 20;

    // Lyrics that go on after the song has ended belong to another edition.
    private const int EndToleranceMs = 5000;

    private readonly TimeSpan _providerTimeout = providerTimeout ?? TimeSpan.FromSeconds(10);
    private readonly TimeSpan _totalTimeout = totalTimeout ?? TimeSpan.FromSeconds(20);
    private readonly Dictionary<ILyricsProvider, long> _pausedUntil = [];

    // The oldest is first. It only lives in memory, for going back to a song or opening the view.
    private readonly List<(string TrackId, bool AcceptsOthers, LyricsResult Result)> _remembered =
    [];

    internal int RememberedCount => _remembered.Count;

    /// <summary>
    /// The services that Aura uses. <see cref="KaralyrProvider"/> and <see cref="AmllProvider"/> are
    /// ready but wait for permission: the policy of Spotify forbids joining its content with the
    /// lyrics of other services, and neither of the two says under which terms an app may use them.
    /// </summary>
    internal static ILyricsProvider[] CreateActiveProviders() =>
        [new LrclibProvider(LyricsHttp.Shared)];

    /// <summary>Fails only if a service could not answer and the others had nothing.</summary>
    internal async Task<LyricsResult> FindAsync(
        Song track,
        bool acceptsOtherVersions,
        CancellationToken cancellationToken
    )
    {
        int known = _remembered.FindIndex(entry =>
            entry.TrackId == track.Id && entry.AcceptsOthers == acceptsOtherVersions
        );
        if (known >= 0)
            return _remembered[known].Result;

        using var total = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        total.CancelAfter(_totalTimeout);
        var best = LyricsResult.None;
        Exception failure = null;
        foreach (var provider in providers)
        {
            if (Environment.TickCount64 < _pausedUntil.GetValueOrDefault(provider))
            {
                failure ??= new LyricsLimitException(TimeSpan.Zero);
                continue;
            }
            LyricsResult found;
            try
            {
                found = await AskAsync(provider, track, acceptsOtherVersions, total.Token);
            }
            catch (Exception error) when (!cancellationToken.IsCancellationRequested)
            {
                failure = error;
                if (error is LyricsLimitException limit)
                    _pausedUntil[provider] =
                        Environment.TickCount64 + (long)limit.Wait.TotalMilliseconds;
                if (total.IsCancellationRequested)
                    break;
                continue;
            }
            cancellationToken.ThrowIfCancellationRequested();
            var lyrics = RemoveWrongTimings(found.Lyrics, track);
            bool hasText = best.Lyrics.Lines.Length > 0;
            if (lyrics.Times.Length > 0 || !hasText && lyrics.Lines.Length > 0)
                best = new(lyrics, false);
            else if (found.IsInstrumental && !hasText)
                best = found;
            if (best.IsInstrumental || best.Lyrics.Times.Length > 0)
            {
                failure = null;
                break;
            }
        }
        if (failure == null)
            Remember(track, acceptsOtherVersions, best);
        else if (best.Lyrics.Lines.Length == 0)
            throw new HttpRequestException("The lyrics services did not answer", failure);
        return best;
    }

    /// <summary>Works away from the window, and leaves a service that does not stop in time.</summary>
    private async Task<LyricsResult> AskAsync(
        ILyricsProvider provider,
        Song track,
        bool acceptsOtherVersions,
        CancellationToken cancellationToken
    )
    {
        using var attempt = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        attempt.CancelAfter(_providerTimeout);
        var token = attempt.Token;
        return await Task.Run(() => provider.FindAsync(track, acceptsOtherVersions, token), token)
            .WaitAsync(token);
    }

    private static Lyrics RemoveWrongTimings(Lyrics lyrics, Song track)
    {
        if (lyrics.Times.Length == 0)
            return lyrics;
        bool isStill = lyrics.Times.Length > 1 && lyrics.Times[0] == lyrics.Times[^1];
        bool isLonger = track.Duration > 0 && lyrics.Times[^1] > track.Duration + EndToleranceMs;
        return isStill || isLonger ? new() { Lines = lyrics.Lines } : lyrics;
    }

    private void Remember(Song track, bool acceptsOtherVersions, LyricsResult result)
    {
        if (_remembered.Count >= MaxRemembered)
            _remembered.RemoveAt(0);
        _remembered.Add((track.Id, acceptsOtherVersions, result));
    }
}
