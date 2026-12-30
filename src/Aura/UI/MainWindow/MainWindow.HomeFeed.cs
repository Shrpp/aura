namespace Aura;

internal sealed partial class MainWindow
{
    private const int HomeRefreshMs = 20 * 60000;

    // Spotify counts requests in windows of 30 seconds, so this part waits for the next one.
    private const int ReleasesDelayMs = 40000;
    private const int RecentItemCount = 5;
    private const int ReleaseArtists = 12;
    private const int ReleaseArtistsPerDay = 6;
    private const int ReleaseMaxAgeDays = 60;
    private const int ReleasesShown = 4;

    private sealed record Release(MediaItem Album, DateTime Date);

    private sealed record SavedReleases(DateTime Day, List<Release> Items);

    private static string ReleasesFile => ServiceSecret.GetFile("releases");

    private readonly List<MediaItem> _recentItems = [];
    private readonly List<Release> _newReleases = [];
    private List<Song> _dailyMix = [];
    private DjMixer _dailyMixer;
    private bool _hasRecentHistory;
    private bool _isLoadingHome;
    private long _homeLoadedAt;

    private void ResetHome()
    {
        _recentItems.Clear();
        _newReleases.Clear();
        ServiceSecret.Delete(ReleasesFile);
        ServiceSecret.Delete(SavedMusicFile);
        _likedSongs.ForgetSaved();
        ForgetSavedCharts();
        _genreReader.Forget();
        _dailyMix = [];
        _dailyMixer = null;
        _hasRecentHistory = false;
        _homeLoadedAt = 0;
        _likedSongs.Total = 0;
        _trackLists.Clear();
        _history.Clear();
    }

    private void RefreshHome()
    {
        if (
            !_isTestMode
            && _spotify.Connected
            && !_isLoadingHome
            && (_homeLoadedAt == 0 || NowMs - _homeLoadedAt > HomeRefreshMs)
        )
            RunAndReport(LoadHomeAsync);
    }

    /// <summary>Each part appears as soon as it is ready, and any of them can be missing.</summary>
    private async Task LoadHomeAsync()
    {
        int sessionEpoch = _spotify.SessionEpoch;
        bool IsCurrent() => !IsDisposed && sessionEpoch == _spotify.SessionEpoch;
        _isLoadingHome = true;
        RunAndReport(LoadFeaturedCoversAsync);
        try
        {
            await LoadRecentAsync(IsCurrent);
            await PrepareDailyMixAsync(IsCurrent);
            if (!ShowSavedReleases())
            {
                await Task.Delay(ReleasesDelayMs);
                await LoadNewReleasesAsync(IsCurrent);
            }
            if (IsCurrent())
                _homeLoadedAt = NowMs;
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
        JsonNode history = _spotify.CanReadRecent
            ? await _spotify.TrySendAsync("me/player/recently-played?limit=50")
            : null;
        var items = ParseRecentItems(history, KnownPlaylists);
        bool hasHistory = items.Count >= RecentItemCount;
        if (!hasHistory && _spotify.CanReadTop)
            items = ParseTopAlbums(
                await _spotify.TrySendAsync("me/top/tracks?limit=50&time_range=short_term")
            );
        if (!isCurrent())
            return;
        _hasRecentHistory = hasHistory;
        _recentItems.Clear();
        _recentItems.AddRange(items.Take(RecentItemCount + 3));
        Invalidate();
    }

    private IReadOnlyList<MediaItem> KnownPlaylists =>
        [
            .. _library.Playlists.Items,
            .. SpotifyLists.Featured.Concat(SpotifyLists.Countries).Select(Localize),
        ];

    private static MediaItem GetAlbumItem(Song track) =>
        new(track.AlbumId, track.Album, track.Cover, track.PrimaryArtist);

    /// <summary>The playlist that was playing, or the album when it was not one of ours.</summary>
    private static List<MediaItem> ParseRecentItems(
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

    private async Task PrepareDailyMixAsync(Func<bool> isCurrent)
    {
        // The DJ may already be building its own mix.
        if (_isBuildingDj)
            return;
        var mixer = await BuildDjMixerAsync(false, isCurrent);
        if (mixer == null || !isCurrent())
            return;
        _dailyMixer = mixer;
        PlanDailyMix();
    }

    /// <summary>Uses the prepared mix once. The next press gets a different one.</summary>
    private List<Song> TakeDailyMix()
    {
        var mix = _dailyMix.Where(track => track.Id != _currentTrack?.Id).ToList();
        _dailyMix = [];
        return mix;
    }

    private void PlanDailyMix()
    {
        if (_dailyMixer == null)
            return;
        _dailyMix = _dailyMixer.Build(
            Taste.Level,
            Taste,
            DjMixer.SessionLength,
            DateTimeOffset.UtcNow,
            excluded: new[] { _currentTrack }.OfType<Song>()
        );
        Invalidate();
    }

    private void SetDjLevel(DjLevel level)
    {
        if (Taste.Level == level)
            return;
        _previousDjLevel = Taste.Level;
        _djLevelChangedAt = NowMs;
        _motion.Animate((int)DjLevelDurationMs + 20);
        Taste.Level = level;
        SaveTaste();
        PlanDailyMix();
    }

    /// <summary>
    /// Asking for the releases of each artist takes many requests, and Spotify can answer with a
    /// limit of several hours. Once a day is enough.
    /// </summary>
    /// <returns>True when the saved ones are from today.</returns>
    private bool ShowSavedReleases()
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
        _newReleases.Clear();
        _newReleases.AddRange(saved.Items);
        Invalidate();
        return saved.Day == DateTime.Today;
    }

    private async Task LoadNewReleasesAsync(Func<bool> isCurrent)
    {
        if (_spotify.IsLimited(ArtistAlbumsKind))
            return;
        var artists = (await ReadFavouriteArtistsAsync()).Take(ReleaseArtists).ToList();
        // Half of the artists each day. The others keep what was found the day before.
        if (artists.Count > ReleaseArtistsPerDay)
            artists = artists.Where((_, i) => i % 2 == DateTime.Today.DayOfYear % 2).ToList();
        var found = _newReleases
            .Where(release => (DateTime.Today - release.Date).Days <= ReleaseMaxAgeDays)
            .ToList();
        bool hasAnswer = false;
        // One at a time, so that opening Aura does not use up Spotify's request limit.
        foreach (string id in artists)
        {
            if (!isCurrent())
                return;
            var page = await _spotify.TrySendAsync(
                ArtistAlbumsKind.Replace("*", id) + "?limit=5&include_groups=album,single"
            );
            hasAnswer |= page != null;
            found.AddRange(ParseReleases(page, DateTime.Today));
        }
        // Without an answer from Spotify, keep the ones from another day.
        if (!isCurrent() || !hasAnswer)
            return;
        _newReleases.Clear();
        _newReleases.AddRange(
            found
                .DistinctBy(release => release.Album.Id)
                .OrderByDescending(release => release.Date)
                .Take(ReleasesShown)
        );
        ServiceSecret.Save(
            ReleasesFile,
            JsonSerializer.Serialize(new SavedReleases(DateTime.Today, _newReleases))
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
        if (_spotify.CanReadTop)
            Add(await _spotify.TrySendAsync("me/top/artists?limit=8&time_range=short_term"));
        if (_spotify.CanReadFollowed)
            Add((await _spotify.TrySendAsync("me/following?type=artist&limit=20"))?["artists"]);
        return ids.Distinct().ToList();
    }

    private static IEnumerable<Release> ParseReleases(JsonNode page, DateTime today)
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
