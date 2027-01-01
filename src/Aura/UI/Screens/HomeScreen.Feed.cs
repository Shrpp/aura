namespace Aura;

internal sealed partial class HomeScreen
{
    private const int HomeRefreshMs = 20 * 60000;

    // Spotify counts requests in windows of 30 seconds, so this part waits for the next one.
    private const int ReleasesDelayMs = 40000;
    private const int RecentItemCount = 5;
    private const int ReleasesShown = 4;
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
        Window.GenreReader.Forget();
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
        RunAndReport(LoadFeaturedCoversAsync);
        try
        {
            Dj.ReadSuggestions();
            bool hasReleases = Window.Releases.ReadSaved();
            await LoadRecentAsync(IsCurrent);
            await Dj.PrepareDailyMixAsync(IsCurrent);
            if (!hasReleases || !Dj.HasTodaysSuggestions)
                await Task.Delay(ReleasesDelayMs);
            if (!Dj.HasTodaysSuggestions && IsCurrent())
                await Dj.FindSuggestionsAsync(IsCurrent);
            if (!hasReleases && IsCurrent())
                await Window.Releases.LoadForHomeAsync(IsCurrent);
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

    internal async Task LoadRecentAsync(Func<bool> isCurrent)
    {
        JsonNode history = Spotify.CanReadRecent
            ? await Spotify.TrySendAsync("me/player/recently-played?limit=50")
            : null;
        if (!isCurrent())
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
