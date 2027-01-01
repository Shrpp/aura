namespace Aura;

/// <summary>
/// Spotify can refuse one kind of request for seconds or for hours. The page says which one and
/// until when, and asks again by itself once the time is over.
/// </summary>
internal sealed partial class MainWindow
{
    internal const string ArtistAlbumsKind = "artists/*/albums";

    // What this page is waiting for. Navigating forgets it, because each page asks when it opens.
    private readonly HashSet<string> _awaitedKinds = [];

    /// <summary>The kinds of request that fill the current page.</summary>
    internal string[] PageRequestKinds =>
        Page switch
        {
            Page.Home => ["me/player/recently-played", "me/tracks", ArtistAlbumsKind],
            Page.Liked => ["me/tracks"],
            Page.Playlist or Page.Duplicates => ["playlists/*/items"],
            Page.Album => ["albums/*/tracks"],
            Page.Playlists => ["me/playlists"],
            Page.SavedAlbums => ["me/albums"],
            Page.FollowedArtists => ["me/following"],
            Page.Releases => [ArtistAlbumsKind],
            Page.Search => ["search"],
            Page.Artist => ["search", ArtistAlbumsKind],
            _ => [],
        };

    /// <summary>Called every second.</summary>
    private void CheckPageLimits()
    {
        if (!Spotify.Connected)
            return;
        foreach (string kind in PageRequestKinds)
        {
            if (Spotify.IsLimited(kind))
                _awaitedKinds.Add(kind);
            else if (_awaitedKinds.Remove(kind))
                RetryPage(kind);
        }
        // The notice counts down.
        if (_awaitedKinds.Count > 0 && Page != Page.Home && !IsMiniPlayer)
            Invalidate();
    }

    private void RetryPage(string kind)
    {
        // Lets a page that does not fill the window ask for the same rows again.
        PrefetchGeneration = -1;
        if (Page == Page.Home)
        {
            HomeScreen.HomeLoadedAt = 0;
            HomeScreen.Refresh();
        }
        else if (Page == Page.Artist && kind != ArtistAlbumsKind)
        {
            if (Tracks.Count < ArtistScreen.FeaturedTrackCount)
                RunAndReport(ArtistScreen.LoadTracksAsync);
        }
        else if (Page == Page.Releases)
            ReleasesScreen.Load();
        else if (Page == Page.Duplicates)
            DuplicatesScreen.Load();
        else if (Page == Page.Artist && ArtistScreen.Releases.Count == 0)
            RunAndReport(ArtistScreen.LoadAlbumsAsync);
        else if (Page == Page.Search && SearchScreen.Offsets.All(offset => offset == 0))
            RunAndReport(() => SearchScreen.FetchAsync(true));
        else if (PageItems is { IsFresh: false } or { Items.Count: 0 })
            RunAndReport(ReloadPageItemsAsync);
        else if (TrackListScreen.CanFilterList && Tracks.Count == 0)
            RunAndReport(LoadTrackPageAsync);
        else if (IsListPage(Page) && ScrollTarget == 0)
            RunAndReport(TrackListScreen.RefreshAsync);
        else
            LoadMoreRows();
        Invalidate();
    }

    /// <summary>
    /// Takes the place of an empty list when the reason is a limit or the connection.
    /// </summary>
    /// <returns>False when there is no such reason, so the page can show its own text.</returns>
    internal bool DrawLimitNotice(string kind, float y)
    {
        if (!Spotify.IsLimited(kind))
            return ConnectionPill.DrawNotice(y);
        var until = Spotify.GetLimit(kind);
        string title = string.Format(
            Translate("Spotify has limited {0}"),
            RateLimitedException.GetContentName(kind)
        );
        string detail = string.Format(
            Translate("Back {0}. It will load by itself."),
            RateLimitedException.DescribeWait(until)
        );
        Canvas.DrawLabel(title, ContentLeft, y, ContentWidth, 26, 17, InkColor, 1);
        Canvas.DrawLabel(detail, ContentLeft, y + 28, ContentWidth, 24, 14, MutedColor);
        return true;
    }
}
