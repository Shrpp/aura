namespace Aura;

/// <summary>Opens a Spotify link pasted in the search field.</summary>
internal sealed partial class MainWindow
{
    /// <summary>
    /// Accepts "https://open.spotify.com/playlist/…" and "spotify:playlist:…". Returns null for
    /// any other text.
    /// </summary>
    internal static (string Kind, string Id)? ParseLink(string text)
    {
        var match = Regex.Match(
            text.Trim(),
            @"^(?:https?://open\.spotify\.com/(?:intl-[a-z-]+/)?|spotify:)(playlist|album|artist|track)[/:]([A-Za-z0-9]{22})(?:\?\S*)?$",
            RegexOptions.IgnoreCase
        );
        return match.Success
            ? (match.Groups[1].Value.ToLowerInvariant(), match.Groups[2].Value)
            : null;
    }

    internal async Task OpenLinkAsync(string kind, string id)
    {
        int generation = PageGeneration;
        if (kind == "playlist")
        {
            var playlist = await ReadPlaylistAsync(id);
            if (generation == PageGeneration)
                Navigate(Page.Playlist, playlist);
            return;
        }
        var result = await Spotify.SendAsync(kind + "s/" + id);
        if (generation != PageGeneration || IsDisposed)
            return;
        if (kind == "track")
        {
            // A song has no page of its own, so its album is the place to play it from.
            if (Song.Parse(result) is Song track && IsValidId(track.AlbumId))
                Navigate(
                    Page.Album,
                    new(track.AlbumId, track.Album, track.Cover, track.PrimaryArtist)
                );
            return;
        }
        var item = new MediaItem(id, GetText(result, "name"), GetImageUrl(result));
        if (kind == "artist")
            OpenArtist(item);
        else
            Navigate(Page.Album, item with { Info = GetArtistNames(result) });
    }

    /// <summary>
    /// Personal playlists made by Spotify have no public details, but they still play.
    /// </summary>
    private async Task<MediaItem> ReadPlaylistAsync(string id)
    {
        try
        {
            var result = await Spotify.SendAsync("playlists/" + id);
            return new(
                id,
                GetText(result, "name"),
                GetImageUrl(result),
                GetText(result?["owner"], "display_name"),
                GetNumber(result?["items"] ?? result?["tracks"], "total"),
                GetText(result?["owner"], "id")
            );
        }
        catch (PlaylistAccessException)
        {
            return new(id, "Playlist");
        }
    }
}
