namespace Aura;

/// <summary>
/// The TTML files of AMLL, named after the identifier of the song in Spotify, so they always belong
/// to that edition. It is not active: see <see cref="LyricsFinder.CreateActiveProviders"/>.
/// </summary>
internal sealed class AmllProvider(LyricsHttp http) : ILyricsProvider
{
    private const string Folder =
        "https://raw.githubusercontent.com/amll-dev/amll-ttml-db/main/spotify-lyrics/";

    private static readonly Regex Identifier = new("^spotify:track:([A-Za-z0-9]{22})$");

    public async Task<LyricsResult> FindAsync(
        Song track,
        bool acceptsOtherVersions,
        CancellationToken cancellationToken
    )
    {
        var id = Identifier.Match(track.Id);
        if (!id.Success)
            return LyricsResult.None;
        string file = await http.ReadAsync(
            Folder + id.Groups[1].Value + ".ttml",
            cancellationToken
        );
        return file == null ? LyricsResult.None : new(TtmlLyrics.Parse(file), false);
    }
}
