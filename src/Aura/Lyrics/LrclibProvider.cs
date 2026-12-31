namespace Aura;

/// <summary>LRCLIB, a free service that needs no account or key. Aura always asks it first.</summary>
internal sealed class LrclibProvider(LyricsHttp http) : ILyricsProvider
{
    private const string Service = "https://lrclib.net/api/";

    public async Task<LyricsResult> FindAsync(
        Song track,
        bool acceptsOtherVersions,
        CancellationToken cancellationToken
    )
    {
        var best = LyricsResult.None;
        string exact = await http.ReadAsync(
            Service + LrclibFormat.BuildExactPath(track),
            cancellationToken
        );
        if (exact != null)
        {
            var entry = JsonNode.Parse(exact);
            if (
                LyricsMatch.IsSameEdition(
                    track,
                    GetText(entry, "trackName"),
                    GetText(entry, "albumName")
                )
            )
                best = LrclibFormat.ReadEntry(entry);
        }
        if (best.IsInstrumental || best.Lyrics.Times.Length > 0 || !acceptsOtherVersions)
            return best;
        try
        {
            string matches = await http.ReadAsync(
                Service + LrclibFormat.BuildSearchPath(track),
                cancellationToken
            );
            var other =
                matches == null
                    ? null
                    : LrclibFormat.ChooseMatch(track, JsonNode.Parse(matches) as JsonArray);
            return other == null ? best : LrclibFormat.ReadEntry(other);
        }
        catch (Exception) when (best.Lyrics.Lines.Length > 0)
        {
            // The text without timings is already here, and it is better than an error.
            return best;
        }
    }

    /// <summary>Fails when the service cannot answer.</summary>
    internal static Task CheckAsync() =>
        LyricsHttp.Shared.ReadAsync(
            Service + "search?track_name=a&artist_name=a",
            CancellationToken.None
        );
}
