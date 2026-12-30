namespace Aura;

/// <summary>
/// Keeps Liked on this PC, encrypted. It opens at once, also while Spotify limits Aura, and only
/// what changed is asked again.
/// </summary>
internal sealed partial class MainWindow
{
    private sealed record SavedLibrary(int Total, List<Song> Tracks);

    // A song liked on another device appears here once Liked opens again.
    private const int KnownEditionsDays = 7;

    private Dictionary<string, string> _likedEditions;
    private bool _hasReadLikedEditions;

    private static string SavedLibraryFile => ServiceSecret.GetFile("library");

    /// <summary>
    /// The liked track of each recording code. It saves a search for every song that is not in
    /// Liked, to know whether another edition is. Null when the list on this PC is missing or old.
    /// </summary>
    private Dictionary<string, string> LikedEditions
    {
        get
        {
            if (_hasReadLikedEditions || _isTestMode)
                return _likedEditions;
            _hasReadLikedEditions = true;
            if ((DateTime.Now - File.GetLastWriteTime(SavedLibraryFile)).Days < KnownEditionsDays)
                _likedEditions = GetEditions(ReadSavedLibrary()?.Tracks);
            return _likedEditions;
        }
    }

    private static Dictionary<string, string> GetEditions(List<Song> tracks) =>
        tracks
            ?.Where(track => track.Isrc != "")
            .DistinctBy(track => track.Isrc)
            .ToDictionary(track => track.Isrc, track => track.Id);

    private static SavedLibrary ReadSavedLibrary()
    {
        try
        {
            string text = ServiceSecret.Read(SavedLibraryFile);
            return text == "" ? null : JsonSerializer.Deserialize<SavedLibrary>(text);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private void ForgetSavedLiked()
    {
        ServiceSecret.Delete(SavedLibraryFile);
        _likedEditions = null;
        _hasReadLikedEditions = false;
    }

    private bool RestoreSavedLiked()
    {
        if (_isTestMode || _page != Page.Liked)
            return false;
        var saved = ReadSavedLibrary();
        if (saved?.Tracks is not { Count: > 0 })
            return false;
        _tracks.Clear();
        _tracks.AddRange(saved.Tracks);
        _trackOffset = _tracks.Count;
        _trackTotal = _likedTotal = saved.Total;
        _hasMoreTracks = false;
        // Old enough for the first page to be checked now.
        _tracksReadAt = NowMs - TrackListFreshMs;
        return true;
    }

    /// <summary>Saves the list once it is complete.</summary>
    private void SaveLiked()
    {
        if (_isTestMode || _page != Page.Liked || _hasMoreTracks || _tracks.Count == 0)
            return;
        try
        {
            var library = new SavedLibrary(_trackTotal, _tracks.ToList());
            ServiceSecret.Save(SavedLibraryFile, JsonSerializer.Serialize(library));
            _likedEditions = GetEditions(library.Tracks);
            _hasReadLikedEditions = true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The list is read from Spotify next time.
        }
    }

    /// <summary>
    /// Puts a new first page on top of a known list. Songs are only added at the start, so the
    /// rest continues after the last song of that page.
    /// </summary>
    /// <returns>Null when the counts do not match and the list must be read again.</returns>
    internal static List<Song> MergeFirstPage(
        List<Song> known,
        int knownTotal,
        List<Song> firstPage,
        int total
    )
    {
        if (firstPage.Count == 0)
            return null;
        string last = firstPage[^1].Id;
        int position = known.FindIndex(track => track.Id == last);
        if (position < 0)
            return null;
        List<Song> merged = [.. firstPage, .. known.Skip(position + 1)];
        return merged.Count - known.Count == total - knownTotal ? merged : null;
    }
}
