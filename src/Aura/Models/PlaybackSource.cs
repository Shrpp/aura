namespace Aura;

/// <summary>The list that plays: its name, its address in Spotify and its songs.</summary>
internal sealed record PlaybackSource(
    string Name,
    string ContextUri,
    List<Song> Items,
    // The user edited the queue, so its order is the order of the list.
    bool FollowsQueue = false,
    // How many earlier tracks are sent too, for Previous.
    int PastTracks = 0,
    // Where Spotify gives all its songs, when the ones here can be only a part.
    string ListPath = null
)
{
    internal const string LikedPath = "me/tracks";

    private const string PlaylistPrefix = "spotify:playlist:";

    internal static string GetPlaylistPath(string id) =>
        IsValidId(id) && !SpotifyLists.IsOwnedBySpotify(id) ? $"playlists/{id}/items" : null;

    /// <summary>Null when these are all the songs, or when Spotify does not give them.</summary>
    internal string GetListPath() =>
        ListPath
        ?? (
            ContextUri?.StartsWith(PlaylistPrefix) == true
                ? GetPlaylistPath(ContextUri[PlaylistPrefix.Length..])
                : null
        );

    /// <summary>A path read from a file is not trusted before it goes in a request.</summary>
    internal static bool IsListPath(string path) =>
        path == LikedPath || Regex.IsMatch(path ?? "", "^playlists/[A-Za-z0-9]{1,64}/items$");

    /// <summary>The saved session finds the DJ again by this name.</summary>
    internal const string DjName = "Aura DJ";

    /// <summary>
    /// The DJ rewrites its list while it plays, so it always sends some earlier songs.
    /// </summary>
    internal const int DjPastTracks = 10;

    internal bool IsDj => Name == DjName;
}
