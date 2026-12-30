namespace Aura;

/// <summary>
/// Keeps the music that the DJ mixes. Gathering it takes about ten requests, and Spotify stops
/// answering for hours when Aura asks too much. Once a day is enough.
/// </summary>
internal sealed partial class MainWindow
{
    private sealed record MusicGroup(
        List<Song> Tracks,
        double Affinity,
        string Playlist = null,
        bool IsLiked = false
    );

    private sealed record SavedMusic(DateTime Day, int LikedTotal, List<MusicGroup> Groups);

    private static string SavedMusicFile => ServiceSecret.GetFile("music");

    private static SavedMusic ReadSavedMusic()
    {
        try
        {
            string text = ServiceSecret.Read(SavedMusicFile);
            var saved = text == "" ? null : JsonSerializer.Deserialize<SavedMusic>(text);
            return saved?.Groups == null ? null : saved;
        }
        catch (JsonException)
        {
            // A damaged file is replaced with the next load.
            return null;
        }
    }

    private static void SaveMusic(SavedMusic music)
    {
        try
        {
            ServiceSecret.Save(SavedMusicFile, JsonSerializer.Serialize(music));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Without the file, Aura asks Spotify again next time.
        }
    }

    private DjMixer CreateMixer(SavedMusic music, bool likedOnly)
    {
        var mixer = new DjMixer(Random.Shared);
        foreach (var group in music.Groups.Where(group => group.IsLiked || !likedOnly))
            mixer.AddKnown(group.Tracks, group.Affinity, group.Playlist);
        _djPoolSize = mixer.Count;
        _likedSongs.Total = music.LikedTotal;
        Invalidate();
        return mixer;
    }

    /// <summary>Gathers the user's music. Returns null if the user cancelled meanwhile.</summary>
    private async Task<DjMixer> BuildDjMixerAsync(bool likedOnly, Func<bool> isCurrent)
    {
        var saved = ReadSavedMusic();
        if (!likedOnly && saved?.Day == DateTime.Today)
            return CreateMixer(saved, false);
        SavedMusic music;
        bool isComplete;
        try
        {
            (music, isComplete) = await GatherMusicAsync(likedOnly, isCurrent);
        }
        catch (Exception ex)
            when (saved != null && ex is InvalidOperationException or HttpRequestException)
        {
            // Yesterday's music is better than no DJ.
            return isCurrent() ? CreateMixer(saved, likedOnly) : null;
        }
        if (music == null)
            return null;
        if (!likedOnly && isComplete)
            SaveMusic(music);
        else if (!isComplete && saved != null)
            music = saved;
        return CreateMixer(music, likedOnly);
    }

    private async Task<(SavedMusic Music, bool IsComplete)> GatherMusicAsync(
        bool likedOnly,
        Func<bool> isCurrent
    )
    {
        const int pageSize = 50;
        const string likedPath = "me/tracks?limit=50&offset=";
        var groups = new List<MusicGroup>();

        void Add(JsonNode page, double affinity, string playlist = null, bool isLiked = false)
        {
            var tracks = SpotifyClient.ParseTracks(page).ToList();
            groups.Add(new(tracks, affinity, playlist, isLiked));
            if (isLiked)
                foreach (var track in tracks)
                    _likedSongs.Remember(track, true);
        }

        var firstLikedPage = _spotify.SendAsync(likedPath + 0);
        // What the user plays now matters more than what they played a year ago.
        (string Range, double Affinity)[] topRanges =
            likedOnly || !_spotify.CanReadTop
                ? []
                : [("short_term", 2.6), ("medium_term", 2), ("long_term", 1.5)];
        var topPages = topRanges
            .Select(top => _spotify.TrySendAsync("me/top/tracks?limit=50&time_range=" + top.Range))
            .ToArray();
        var playlists = likedOnly
            ? []
            : _library.Playlists.Items.OrderBy(_ => Random.Shared.Next()).Take(3).ToArray();
        var playlistPages = playlists
            .Select(item =>
                _spotify.TrySendAsync("playlists/" + item.Id + "/items?limit=50&offset=0")
            )
            .ToArray();
        await Task.WhenAll([firstLikedPage, .. topPages, .. playlistPages]);
        if (!isCurrent())
            return default;

        // The first page holds the most recently saved tracks.
        Add(firstLikedPage.Result, 1.7, isLiked: true);
        for (int i = 0; i < topRanges.Length; i++)
            Add(topPages[i].Result, topRanges[i].Affinity);
        for (int i = 0; i < playlists.Length; i++)
            Add(playlistPages[i].Result, 1, playlists[i].Id);

        // Sample older pages without repeating any.
        int total = GetNumber(firstLikedPage.Result, "total", _likedSongs.Total);
        int pageCount = (total + pageSize - 1) / pageSize;
        var olderPages = await Task.WhenAll(
            Enumerable
                .Range(1, Math.Clamp(pageCount - 1, 0, 2000))
                .OrderBy(_ => Random.Shared.Next())
                .Take(likedOnly ? 5 : 3)
                .Select(page => _spotify.TrySendAsync(likedPath + page * pageSize))
        );
        if (!isCurrent())
            return default;
        foreach (var page in olderPages)
            Add(page, 1.2, isLiked: true);
        // Some playlists are never readable, so they do not count as missing.
        bool isComplete =
            topPages.All(page => page.Result != null) && olderPages.All(page => page != null);
        return (new(DateTime.Today, total, groups), isComplete);
    }
}
