namespace Aura;

/// <summary>
/// Spotify can refuse one kind of request for seconds or for hours. The page says which one and
/// until when, and asks again by itself once the time is over.
/// </summary>
internal sealed partial class MainWindow
{
    private const string ArtistAlbumsKind = "artists/*/albums";

    // What this page is waiting for. Navigating forgets it, because each page asks when it opens.
    private readonly HashSet<string> _awaitedKinds = [];

    /// <summary>The kinds of request that fill the current page.</summary>
    private string[] PageRequestKinds =>
        _page switch
        {
            Page.Home => ["me/player/recently-played", "me/tracks", ArtistAlbumsKind],
            Page.Liked => ["me/tracks"],
            Page.Playlist => ["playlists/*/items"],
            Page.Album => ["albums/*/tracks"],
            Page.Playlists => ["me/playlists"],
            Page.SavedAlbums => ["me/albums"],
            Page.FollowedArtists => ["me/following"],
            Page.Search => ["search"],
            Page.Artist => ["search", ArtistAlbumsKind],
            _ => [],
        };

    /// <summary>Called every second.</summary>
    private void CheckPageLimits()
    {
        if (!_spotify.Connected)
            return;
        foreach (string kind in PageRequestKinds)
        {
            if (_spotify.IsLimited(kind))
                _awaitedKinds.Add(kind);
            else if (_awaitedKinds.Remove(kind))
                RetryPage(kind);
        }
        // The notice counts down.
        if (_awaitedKinds.Count > 0 && _page != Page.Home && !_isMiniPlayer)
            Invalidate();
    }

    private void RetryPage(string kind)
    {
        // Lets a page that does not fill the window ask for the same rows again.
        _prefetchGeneration = -1;
        if (_page == Page.Home)
        {
            _homeLoadedAt = 0;
            RefreshHome();
        }
        else if (_page == Page.Artist && kind != ArtistAlbumsKind)
        {
            if (_tracks.Count < FeaturedTrackCount)
                RunAndReport(LoadArtistTracksAsync);
        }
        else if (_page == Page.Artist && _releases.Count == 0)
            RunAndReport(LoadAlbumsAsync);
        else if (_page == Page.Search && _searchOffsets.All(offset => offset == 0))
            RunAndReport(() => FetchSearchAsync(true));
        else if (_page == Page.Playlists && _playlists.Count == 0)
            RunAndReport(ReloadPlaylistsAsync);
        else if (
            _page == Page.SavedAlbums && _savedAlbums.Count == 0
            || _page == Page.FollowedArtists && _followedArtists.Count == 0
        )
            RunAndReport(ReloadCollectionAsync);
        else if (CanFilterList && _tracks.Count == 0)
            RunAndReport(LoadTrackPageAsync);
        else
            LoadMoreRows();
        Invalidate();
    }

    /// <summary>Takes the place of an empty list when a limit is the reason.</summary>
    /// <returns>False when there is no limit, so the page can show its own text.</returns>
    private bool DrawLimitNotice(string kind, float y)
    {
        if (!_spotify.IsLimited(kind))
            return false;
        var until = _spotify.GetLimit(kind);
        string title = string.Format(
            Translate("Spotify has limited {0}"),
            RateLimitedException.GetContentName(kind)
        );
        string detail = string.Format(
            Translate("Back {0}. It will load by itself."),
            RateLimitedException.DescribeWait(until)
        );
        _canvas.DrawLabel(title, _contentLeft, y, _contentWidth, 26, 17, InkColor, 1);
        _canvas.DrawLabel(detail, _contentLeft, y + 28, _contentWidth, 24, 14, MutedColor);
        return true;
    }
}
