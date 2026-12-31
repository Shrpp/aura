namespace Aura;

/// <summary>
/// Karalyr, a free service with word timings and the same requests as LRCLIB. It is not active:
/// see <see cref="LyricsFinder.CreateActiveProviders"/>.
/// </summary>
internal sealed class KaralyrProvider(LyricsHttp http) : ILyricsProvider
{
    private const string Service = "https://www.karalyr.com/api/";

    public async Task<LyricsResult> FindAsync(
        Song track,
        bool acceptsOtherVersions,
        CancellationToken cancellationToken
    )
    {
        string reply = await http.ReadAsync(
            Service + LrclibFormat.BuildExactPath(track),
            cancellationToken
        );
        if (reply == null)
            return LyricsResult.None;
        var entry = JsonNode.Parse(reply);
        return LrclibFormat.IsSameSong(track, entry)
            ? LrclibFormat.ReadEntry(entry)
            : LyricsResult.None;
    }
}
