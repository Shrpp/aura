namespace Aura;

internal sealed partial class HomeScreen
{
    private const int HomeRefreshMs = 20 * 60000;

    // Spotify counts requests in windows of 30 seconds, so this part waits for the next one.
    private const int SuggestionsDelayMs = 40000;
    private const int RecentItemCount = 5;
    internal List<MediaItem> RecentItems { get; } = [];
    internal bool HasRecentHistory { get; set; }
    private bool _isLoadingHome;
    internal long HomeLoadedAt { get; set; }

    internal void Reset()
    {
        ForgetContent();
        Dj.ForgetSuggestions();
        Window.Releases.Forget();
        ServiceSecret.Delete(Dj.SavedMusicFile);
        LikedSongs.ForgetSaved();
        Window.LikedReader.Forget();
        TrackListScreen.ForgetSavedCharts();
        Window.KnownMusic.Forget();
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
        int failures = Spotify.FailureCount;
        LoadFeaturedCovers();
        try
        {
            Dj.ReadSuggestions();
            // The news go first, and one request at a time, next to the rest.
            RunAndReport(() => LoadNewsAsync(IsCurrent));
            await LoadRecentAsync(IsCurrent);
            await Dj.PrepareDailyMixAsync(IsCurrent);
            // The rest has to wait for the connection, which loads Home again when it returns.
            if (Spotify.FailureCount != failures)
                return;
            if (!Dj.HasTodaysSuggestions)
            {
                await Task.Delay(SuggestionsDelayMs);
                if (IsCurrent())
                    await Dj.FindSuggestionsAsync(IsCurrent);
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

    /// <summary>What is saved appears at once. The songs of the newest releases come later.</summary>
    internal async Task LoadNewsAsync(Func<bool> isCurrent)
    {
        var releases = Window.Releases;
        bool hasToday = releases.ReadSaved();
        await LoadNewsSongsAsync(isCurrent);
        if (hasToday || !isCurrent())
            return;
        await releases.LoadForHomeAsync(isCurrent);
        if (isCurrent())
            await LoadNewsSongsAsync(isCurrent);
    }

    private Task LoadNewsSongsAsync(Func<bool> isCurrent) =>
        Window.Releases.LoadSongsAsync(
            ChooseReleases().Select(release => release.Album).ToList(),
            isCurrent
        );

    internal async Task LoadRecentAsync(Func<bool> isCurrent)
    {
        JsonNode history = Spotify.CanReadRecent
            ? await Spotify.TrySendAsync("me/player/recently-played?limit=50")
            : null;
        // Without an answer, what was there is better than nothing.
        if (!isCurrent() || history == null && RecentItems.Count > 0)
            return;
        Dj.RememberHeard(ParseHeard(history));
        var items = ParseRecentItems(history, KnownPlaylists);
        var albums = ParseRecentItems(history, []);
        // Whoever plays few playlists has the albums that sounded in them.
        bool hasHistory =
            items.Concat(albums).DistinctBy(item => item.Id).Count() >= RecentItemCount;
        if (!hasHistory && Spotify.CanReadTop)
            items = ParseTopAlbums(
                await Spotify.TrySendAsync("me/top/tracks?limit=50&time_range=short_term")
            );
        if (!isCurrent())
            return;
        HasRecentHistory = hasHistory;
        RecentItems.Clear();
        RecentItems.AddRange(items.Take(RecentItemCount + MaxShortcuts));
        _recentAlbums = albums.Take(2 * RecentItemCount).ToList();
        Save();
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
}
