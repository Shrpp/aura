namespace Aura;

/// <summary>The list that plays: its name, its address in Spotify and its songs.</summary>
internal sealed record PlaybackSource(
    string Name,
    string ContextUri,
    List<Song> Items,
    // The user edited the queue, so its order is the order of the list.
    bool FollowsQueue = false,
    // How many earlier tracks are sent too, for Previous.
    int PastTracks = 0
)
{
    /// <summary>The saved session finds the DJ again by this name.</summary>
    internal const string DjName = "Aura DJ";

    /// <summary>
    /// The DJ rewrites its list while it plays, so it always sends some earlier songs.
    /// </summary>
    internal const int DjPastTracks = 10;

    internal bool IsDj => Name == DjName;
}
