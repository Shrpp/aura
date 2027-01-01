namespace Aura;

/// <summary>
/// The playlists that Spotify mixes. Spotify does not say which ones have Mix turned on, but it
/// was seen to change the speed of some songs to match the rhythm of the one before. So a
/// playlist is known after its first mix of that kind.
/// </summary>
internal sealed class MixedPlaylists
{
    private const string PlaylistPrefix = "spotify:playlist:";

    /// <summary>
    /// Most changes keep the normal speed: two of every three in the one that was measured. After this many changes in a row at the normal
    /// speed, the user probably turned Mix off.
    /// </summary>
    private const int ChangesToForget = 12;

    /// <summary>Less than this is only the rounding of a number.</summary>
    private const double SmallestDifference = .001;

    /// <summary>The address of each playlist, with its changes of song since the last mix.</summary>
    private Dictionary<string, int> _changes;

    internal static string SavedFile => ServiceSecret.GetFile("mixed-playlists");

    private Dictionary<string, int> Changes =>
        _changes ??= SavedJson.Read<Dictionary<string, int>>(SavedFile) ?? [];

    internal bool Contains(string uri) => uri != null && Changes.ContainsKey(uri);

    internal bool Contains(MediaItem playlist) =>
        playlist != null && Contains(PlaylistPrefix + playlist.Id);

    /// <param name="uri">What plays, which can also be an album or nothing that Spotify knows.</param>
    /// <param name="hasChanged">The song ended and another one followed it.</param>
    internal void Learn(string uri, double speed, bool hasChanged)
    {
        if (!uri.StartsWith(PlaylistPrefix))
            return;
        bool isKnown = Changes.TryGetValue(uri, out int changes);
        if (speed > 0 && Math.Abs(speed - 1) > SmallestDifference)
        {
            if (isKnown && changes == 0)
                return;
            Changes[uri] = 0;
        }
        else if (isKnown && hasChanged)
        {
            if (changes + 1 < ChangesToForget)
                Changes[uri] = changes + 1;
            else
                Changes.Remove(uri);
        }
        else
            return;
        Save();
    }

    internal void Forget()
    {
        ServiceSecret.Delete(SavedFile);
        _changes = [];
    }

    private void Save()
    {
        try
        {
            SavedJson.Save(SavedFile, Changes);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // It is still known until Aura closes.
        }
    }
}
