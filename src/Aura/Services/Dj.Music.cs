namespace Aura;

/// <summary>
/// Keeps the music that the DJ mixes. Gathering it takes about ten requests, and Spotify stops
/// answering for hours when Aura asks too much. Once a day is enough. Liked Songs come whole from
/// this PC once Aura has read them, and until then from some of their pages.
/// </summary>
internal sealed partial class Dj
{
    internal sealed record MusicGroup(
        List<Song> Tracks,
        double Affinity,
        string Playlist = null,
        bool IsLiked = false
    );

    /// <param name="Known">
    /// Every song of the user seen until now, as numbers. Each day only brings a sample of their
    /// music, and this joins the samples so that nothing of theirs passes for new.
    /// </param>
    internal sealed record SavedMusic(
        DateTime Day,
        int LikedTotal,
        List<MusicGroup> Groups,
        HashSet<long> Known = null
    );

    private const int MaxKnownTracks = 20000;

    internal static string SavedMusicFile => ServiceSecret.GetFile("music");

    internal static SavedMusic ReadSavedMusic()
    {
        try
        {
            string text = ServiceSecret.Read(SavedMusicFile);
            SavedMusic saved = text == "" ? null : JsonSerializer.Deserialize<SavedMusic>(text);
            return saved?.Groups == null ? null : saved;
        }
        catch (JsonException)
        {
            // A damaged file is replaced with the next load.
            return null;
        }
    }

    internal static void SaveMusic(SavedMusic music)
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

    /// <summary>The songs that Spotify says the user plays most, on any device.</summary>
    internal HashSet<string> MostPlayed { get; private set; } = [];

    /// <summary>For the shuffle, which mixes what sounds often with what seldom does.</summary>
    private Player.Habits ReadHabits()
    {
        const int recentHours = 12;
        var now = DateTimeOffset.UtcNow;
        return new(
            track =>
                MostPlayed.Contains(ListeningTaste.GetTrackKey(track))
                || Taste.IsFavourite(track, now),
            track => Taste.WasPlayedSince(track, now.AddHours(-recentHours))
        );
    }

    /// <summary>The whole list of Liked Songs is on this PC, and the mix was made without it.</summary>
    internal async Task UseWholeLikedAsync()
    {
        int sessionEpoch = Spotify.SessionEpoch;
        if (DailyMixer != null)
            await PrepareDailyMixAsync(() => !IsClosed && sessionEpoch == Spotify.SessionEpoch);
    }

    /// <param name="Numbers">One for each recording, as in <see cref="SavedMusic.Known"/>.</param>
    private sealed record WholeLiked(int Total, List<Song> Tracks, HashSet<long> Numbers);

    /// <param name="liked">All the Liked Songs, or null when this PC does not have them yet.</param>
    private DjMixer CreateMixer(SavedMusic music, bool likedOnly, WholeLiked liked)
    {
        // The other groups are Liked Songs and playlists.
        if (!likedOnly)
            MostPlayed = music
                .Groups.Where(group => !group.IsLiked && group.Playlist == null)
                .SelectMany(group => group.Tracks)
                .Select(ListeningTaste.GetTrackKey)
                .ToHashSet();
        var known = music.Known ?? JoinKnown(null, music.Groups);
        var mixer = new DjMixer(Random.Shared, track =>
            ListeningTaste.GetRecordingNumber(track) is var number
                && (known.Contains(number) || liked?.Numbers.Contains(number) == true)
            || LikedSongs.FindSavedEdition(track) != null
        );
        foreach (MusicGroup group in music.Groups.Where(group => group.IsLiked || !likedOnly))
        {
            if (!group.IsLiked || liked == null)
                mixer.AddKnown(group.Tracks, group.Affinity, group.Playlist);
            if (group.IsLiked)
                LikedSongs.AddListed(group.Tracks);
        }
        if (liked != null)
            mixer.AddLiked(liked.Tracks);
        PoolSize = mixer.Count;
        LikedSongs.Total = liked?.Total ?? music.LikedTotal;
        Invalidate();
        return mixer;
    }

    private static HashSet<long> JoinKnown(HashSet<long> earlier, List<MusicGroup> groups)
    {
        var numbers = groups
            .SelectMany(group => group.Tracks)
            .Select(ListeningTaste.GetRecordingNumber)
            .ToHashSet();
        numbers.UnionWith((earlier ?? []).Take(MaxKnownTracks - numbers.Count));
        return numbers;
    }

    /// <summary>Gathers the user's music. Returns null if the user cancelled meanwhile.</summary>
    internal async Task<DjMixer> BuildMixerAsync(bool likedOnly, Func<bool> isCurrent)
    {
        SavedMusic saved = ReadSavedMusic();
        var liked = await ReadWholeLikedAsync();
        if (!isCurrent())
            return null;
        if (likedOnly && liked != null)
            return CreateMixer(new(DateTime.Today, liked.Total, []), true, liked);
        if (!likedOnly && saved?.Day == DateTime.Today)
            return CreateMixer(saved, false, liked);
        SavedMusic music;
        bool isComplete;
        try
        {
            (music, isComplete) = await GatherMusicAsync(likedOnly, liked != null, isCurrent);
        }
        catch (Exception ex)
            when (saved != null && ex is InvalidOperationException or HttpRequestException)
        {
            // Yesterday's music is better than no DJ.
            return isCurrent() ? CreateMixer(saved, likedOnly, liked) : null;
        }
        if (music == null)
            return null;
        music = music with { Known = JoinKnown(saved?.Known, music.Groups) };
        // The first page also tells what the user liked on the phone.
        if (
            liked != null
            && LikedSongs.MergeFirstPage(
                liked.Tracks,
                liked.Total,
                music.Groups[0].Tracks,
                music.LikedTotal
            )
                is { } merged
        )
        {
            if (music.LikedTotal != liked.Total)
                await LikedSongs.SaveAsync(music.LikedTotal, merged);
            if (!isCurrent())
                return null;
            liked = liked with { Total = music.LikedTotal, Tracks = merged };
        }
        if (!likedOnly && isComplete)
            SaveMusic(music);
        else if (!isComplete && saved != null)
            music = saved;
        return CreateMixer(music, likedOnly, liked);
    }

    /// <summary>In another thread, because thousands of songs would stop the window.</summary>
    private Task<WholeLiked> ReadWholeLikedAsync() =>
        Task.Run(() =>
            LikedSongs.ReadSaved() is { Tracks.Count: > 0 } saved
                ? new WholeLiked(
                    saved.Total,
                    saved.Tracks,
                    saved.Tracks.Select(ListeningTaste.GetRecordingNumber).ToHashSet()
                )
                : null
        );

    private async Task<(SavedMusic Music, bool IsComplete)> GatherMusicAsync(
        bool likedOnly,
        bool hasWholeLiked,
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
                    LikedSongs.Remember(track, true);
        }

        var firstLikedPage = Spotify.SendAsync(likedPath + 0);
        // What the user plays now matters more than what they played a year ago.
        (string Range, double Affinity)[] topRanges =
            likedOnly || !Spotify.CanReadTop
                ? []
                : [("short_term", 2.6), ("medium_term", 2), ("long_term", 1.5)];
        var topPages = topRanges
            .Select(top => Spotify.TrySendAsync("me/top/tracks?limit=50&time_range=" + top.Range))
            .ToArray();
        var playlists = likedOnly
            ? []
            : Library.Playlists.Items.OrderBy(_ => Random.Shared.Next()).Take(3).ToArray();
        var playlistPages = playlists
            .Select(item =>
                Spotify.TrySendAsync("playlists/" + item.Id + "/items?limit=50&offset=0")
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
        int total = GetNumber(firstLikedPage.Result, "total", LikedSongs.Total);
        int pageCount = (total + pageSize - 1) / pageSize;
        var olderPages = await Task.WhenAll(
            Enumerable
                .Range(1, Math.Clamp(pageCount - 1, 0, 2000))
                .OrderBy(_ => Random.Shared.Next())
                .Take(
                    hasWholeLiked ? 0
                    : likedOnly ? 5
                    : 3
                )
                .Select(page => Spotify.TrySendAsync(likedPath + page * pageSize))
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
