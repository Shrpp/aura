namespace Aura;

internal sealed partial class HomeScreen
{
    private const int HomeRefreshMs = 20 * 60000;

    // Spotify counts requests in windows of 30 seconds, so this part waits for the next one.
    private const int ReleasesDelayMs = 40000;
    private const int RecentItemCount = 5;
    private const int ReleaseArtists = 12;
    internal const int ReleaseArtistsPerDay = 6;
    private const int ReleaseMaxAgeDays = 60;
    private const int ReleasesShown = 4;
    internal List<MediaItem> RecentItems { get; } = [];
    internal List<Release> NewReleases { get; } = [];
    internal bool HasRecentHistory { get; set; }
    private bool _isLoadingHome;
    internal long HomeLoadedAt { get; set; }

    internal sealed record Release(MediaItem Album, DateTime Date);

    internal sealed record SavedReleases(DateTime Day, List<Release> Items);

    internal static string ReleasesFile => ServiceSecret.GetFile("releases");

    internal void Reset()
    {
        RecentItems.Clear();
        NewReleases.Clear();
        ServiceSecret.Delete(ReleasesFile);
        ServiceSecret.Delete(Dj.SavedMusicFile);
        LikedSongs.ForgetSaved();
        TrackListScreen.ForgetSavedCharts();
        Window.GenreReader.Forget();
        Dj.DailyMix = [];
        Dj.DailyMixer = null;
        HasRecentHistory = false;
        HomeLoadedAt = 0;
        LikedSongs.Total = 0;
        Window.TrackListScreen.TrackLists.Clear();
        Window.History.Clear();
    }

    internal void Refresh()
    {
        if (
            !IsTestMode
            && Spotify.Connected
            && !_isLoadingHome
            && (HomeLoadedAt == 0 || NowMs - HomeLoadedAt > HomeRefreshMs)
        )
            RunAndReport(LoadAsync);
    }

    /// <summary>Each part appears as soon as it is ready, and any of them can be missing.</summary>
    private async Task LoadAsync()
    {
        int sessionEpoch = Spotify.SessionEpoch;
        bool IsCurrent() => !IsDisposed && sessionEpoch == Spotify.SessionEpoch;
        _isLoadingHome = true;
        RunAndReport(LoadFeaturedCoversAsync);
        try
        {
            await LoadRecentAsync(IsCurrent);
            await Dj.PrepareDailyMixAsync(IsCurrent);
            if (!ShowSavedReleases())
            {
                await Task.Delay(ReleasesDelayMs);
                await LoadNewReleasesAsync(IsCurrent);
            }
            if (IsCurrent())
                HomeLoadedAt = NowMs;
        }
        catch (Exception ex) when (ex is InvalidOperationException or HttpRequestException)
        {
            // Home stays usable with what it already shows. It tries again later.
        }
        finally
        {
            _isLoadingHome = false;
        }
    }

    private async Task LoadRecentAsync(Func<bool> isCurrent)
    {
        JsonNode history = Spotify.CanReadRecent
            ? await Spotify.TrySendAsync("me/player/recently-played?limit=50")
            : null;
        if (!isCurrent())
            return;
        Dj.RememberHeard(ParseHeard(history));
        var items = ParseRecentItems(history, KnownPlaylists);
        bool hasHistory = items.Count >= RecentItemCount;
        if (!hasHistory && Spotify.CanReadTop)
            items = ParseTopAlbums(
                await Spotify.TrySendAsync("me/top/tracks?limit=50&time_range=short_term")
            );
        if (!isCurrent())
            return;
        HasRecentHistory = hasHistory;
        RecentItems.Clear();
        RecentItems.AddRange(items.Take(RecentItemCount + 3));
        Invalidate();
    }

    private IReadOnlyList<MediaItem> KnownPlaylists =>
        [
            .. Library.Playlists.Items,
            .. SpotifyLists.Featured.Concat(SpotifyLists.Countries).Select(Localize),
        ];

    internal static IEnumerable<(Song Track, DateTimeOffset PlayedAt)> ParseHeard(JsonNode history)
    {
        foreach (var row in history?["items"] as JsonArray ?? [])
            if (
                Song.Parse(row?["track"]) is Song track
                && DateTimeOffset.TryParse(
                    GetText(row, "played_at"),
                    CultureInfo.InvariantCulture,
                    out var playedAt
                )
            )
                yield return (track, playedAt);
    }

    private static MediaItem GetAlbumItem(Song track) =>
        new(track.AlbumId, track.Album, track.Cover, track.PrimaryArtist);

    /// <summary>The playlist that was playing, or the album when it was not one of ours.</summary>
    internal static List<MediaItem> ParseRecentItems(
        JsonNode history,
        IReadOnlyList<MediaItem> playlists
    )
    {
        var items = new List<MediaItem>();
        foreach (var row in history?["items"] as JsonArray ?? [])
        {
            string context = GetText(row?["context"], "uri");
            var playlist = context.StartsWith("spotify:playlist:")
                ? playlists.FirstOrDefault(item => context.EndsWith(":" + item.Id))
                : null;
            var track = Song.Parse(row?["track"]);
            var item = playlist ?? (track == null ? null : GetAlbumItem(track));
            if (item != null && item.Id != "" && item.Cover != "")
                items.Add(item);
        }
        return items.DistinctBy(item => item.Id).ToList();
    }

    private static List<MediaItem> ParseTopAlbums(JsonNode top) =>
        SpotifyClient
            .ParseTracks(top)
            .Select(GetAlbumItem)
            .Where(item => item.Id != "" && item.Cover != "")
            .DistinctBy(item => item.Id)
            .ToList();

    /// <summary>
    /// Asking for the releases of each artist takes many requests, and Spotify can answer with a
    /// limit of several hours. Once a day is enough.
    /// </summary>
    /// <returns>True when the saved ones are from today.</returns>
    internal bool ShowSavedReleases()
    {
        SavedReleases saved = null;
        try
        {
            string text = ServiceSecret.Read(ReleasesFile);
            saved = text == "" ? null : JsonSerializer.Deserialize<SavedReleases>(text);
        }
        catch (JsonException)
        {
            // A damaged file is replaced with the next load.
        }
        if (saved?.Items == null)
            return false;
        NewReleases.Clear();
        NewReleases.AddRange(saved.Items);
        Invalidate();
        return saved.Day == DateTime.Today;
    }

    internal async Task LoadNewReleasesAsync(Func<bool> isCurrent)
    {
        if (Spotify.IsLimited(MainWindow.ArtistAlbumsKind))
            return;
        var artists = (await ReadFavouriteArtistsAsync()).Take(ReleaseArtists).ToList();
        // Half of the artists each day. The others keep what was found the day before.
        if (artists.Count > ReleaseArtistsPerDay)
            artists = artists.Where((_, i) => i % 2 == DateTime.Today.DayOfYear % 2).ToList();
        var found = NewReleases
            .Where(release => (DateTime.Today - release.Date).Days <= ReleaseMaxAgeDays)
            .ToList();
        bool hasAnswer = false;
        // One at a time, so that opening Aura does not use up Spotify's request limit.
        foreach (string id in artists)
        {
            if (!isCurrent())
                return;
            var page = await Spotify.TrySendAsync(
                MainWindow.ArtistAlbumsKind.Replace("*", id)
                    + "?limit=5&include_groups=album,single"
            );
            hasAnswer |= page != null;
            found.AddRange(ParseReleases(page, DateTime.Today));
        }
        // Without an answer from Spotify, keep the ones from another day.
        if (!isCurrent() || !hasAnswer)
            return;
        NewReleases.Clear();
        NewReleases.AddRange(
            found
                .DistinctBy(release => release.Album.Id)
                .OrderByDescending(release => release.Date)
                .Take(ReleasesShown)
        );
        ServiceSecret.Save(
            ReleasesFile,
            JsonSerializer.Serialize(new SavedReleases(DateTime.Today, NewReleases))
        );
        Invalidate();
    }

    private async Task<List<string>> ReadFavouriteArtistsAsync()
    {
        var ids = new List<string>();
        void Add(JsonNode page) =>
            ids.AddRange(
                (page?["items"] as JsonArray ?? [])
                    .Select(artist => GetText(artist, "id"))
                    .Where(IsValidId)
            );
        if (Spotify.CanReadTop)
            Add(await Spotify.TrySendAsync("me/top/artists?limit=8&time_range=short_term"));
        if (Spotify.CanReadFollowed)
            Add((await Spotify.TrySendAsync("me/following?type=artist&limit=20"))?["artists"]);
        return ids.Distinct().ToList();
    }

    internal static IEnumerable<Release> ParseReleases(JsonNode page, DateTime today)
    {
        foreach (var album in page?["items"] as JsonArray ?? [])
        {
            // Old albums only give the year, so they are not new releases.
            bool hasDate = DateTime.TryParseExact(
                GetText(album, "release_date"),
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var date
            );
            if (
                !hasDate
                || !IsValidId(GetText(album, "id"))
                || (today - date).Days is < 0 or > ReleaseMaxAgeDays
            )
                continue;
            yield return new(
                new(
                    GetText(album, "id"),
                    GetText(album, "name"),
                    GetImageUrl(album),
                    GetArtistNames(album)
                ),
                date
            );
        }
    }
}
