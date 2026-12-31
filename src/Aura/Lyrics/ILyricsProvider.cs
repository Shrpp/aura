namespace Aura;

/// <summary>What a service knows about the lyrics of one song. The lyrics are never null.</summary>
internal readonly record struct LyricsResult(Lyrics Lyrics, bool IsInstrumental)
{
    internal static LyricsResult None => new(new(), false);
}

/// <summary>
/// A service with lyrics. To add one, write its class and put it in the list of
/// <see cref="LyricsFinder.CreateActiveProviders"/>. Nothing else changes.
/// </summary>
internal interface ILyricsProvider
{
    /// <summary>
    /// Gives <see cref="LyricsResult.None"/> when the service does not have the song, and throws
    /// when it cannot answer. It must reject the lyrics of another song or edition.
    /// </summary>
    Task<LyricsResult> FindAsync(
        Song track,
        bool acceptsOtherVersions,
        CancellationToken cancellationToken
    );
}
