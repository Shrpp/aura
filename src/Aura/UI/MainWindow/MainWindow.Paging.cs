namespace Aura;

internal sealed partial class MainWindow
{
    private int _scroll;
    private int _scrollLimit;
    private int _trackOffset;
    private bool _isLoadingTracks;
    private bool _hasMoreTracks;
    private long _loadingStartedAt;
    private int _prefetchGeneration = -1;
    private string _prefetchOffset = "";
    private Page _prefetchPage;

    private async Task LoadTrackPageAsync()
    {
        if (_isLoadingTracks || !_spotify.Connected)
            return;
        if (_page == Page.Search)
        {
            await FetchSearchAsync(false);
            return;
        }
        if (IsSpotifyList)
        {
            _isPlaylistBlocked = true;
            return;
        }
        int id = _pageGeneration;
        _isLoadingTracks = true;
        BeginLoader();
        try
        {
            var result = await _spotify.SendAsync(GetTrackPagePath(_trackOffset));
            if (id != _pageGeneration)
                return;
            if (_trackOffset == 0)
                _tracksReadAt = NowMs;
            AddTrackPage(result);
        }
        catch (PlaylistAccessException) when (id == _pageGeneration && _page == Page.Playlist)
        {
            _isPlaylistBlocked = true;
            _hasMoreTracks = false;
        }
        catch (Exception) when (id != _pageGeneration) { }
        finally
        {
            if (id == _pageGeneration)
            {
                _isLoadingTracks = false;
                Invalidate();
            }
        }
    }

    private string GetTrackPagePath(int offset)
    {
        string path = _page switch
        {
            Page.Liked => "me/tracks",
            Page.Album => "albums/" + _currentItem.Id + "/tracks",
            _ => "playlists/" + _currentItem.Id + "/items",
        };
        return path + "?limit=50&offset=" + offset;
    }

    private void AddTrackPage(JsonNode result)
    {
        _trackTotal = GetNumber(result, "total", _trackTotal);
        if (_page == Page.Liked)
            _likedSongs.Total = _trackTotal;
        int count = (result?["items"] as JsonArray)?.Count ?? 0;
        var batch = SpotifyClient
            .ParseTracks(result)
            .Select(track =>
                _page == Page.Album
                    ? track with
                    {
                        Cover = _currentItem.Cover,
                        Album = _currentItem.Name,
                    }
                    : track
            )
            .ToList();
        if (_tracks.Count == 0)
            StartCrossfade();
        _tracks.AddRange(batch);
        if (_page == Page.Liked)
        {
            foreach (var track in batch)
                _likedSongs.Remember(track, true);
        }
        else if (!_isTestMode)
            RunAndReport(() => _likedSongs.LoadAsync(batch));
        _trackOffset += count;
        _hasMoreTracks = count > 0 && result?["next"] != null;
        SaveLiked();
    }

    /// <summary>The list of the user in this page, or null in the other pages.</summary>
    private ItemList PageItems =>
        _page switch
        {
            Page.Playlists => _library.Playlists,
            Page.SavedAlbums => _library.Albums,
            Page.FollowedArtists => _library.Artists,
            _ => null,
        };

    private Task ReloadPageItemsAsync() => ShowLoaderAsync(PageItems.ReloadAsync());

    private async Task ShowLoaderAsync(Task loading)
    {
        if (!loading.IsCompleted)
            BeginLoader();
        await loading;
    }

    private bool IsFetching =>
        PageItems != null ? PageItems.IsLoading
        : _page == Page.Artist ? _isLoadingAlbums
        : _isLoadingTracks;

    private bool ShouldShowLoader =>
        !_isMiniPlayer
        && _overlay == Overlay.None
        && (IsFetching || _page == Page.Devices && _isScanningDevices);

    private bool HasNextPage =>
        _page switch
        {
            Page.Playlists or Page.SavedAlbums or Page.FollowedArtists => PageItems.HasMore,
            Page.Artist => _hasMoreAlbums,
            Page.Playlist or Page.Liked or Page.Album or Page.Search => _hasMoreTracks,
            _ => false,
        };

    /// <summary>Where the next page starts. Some lists do not use numbers.</summary>
    private string PageOffset =>
        _page switch
        {
            Page.Playlists or Page.SavedAlbums or Page.FollowedArtists => PageItems.Next,
            Page.Artist => _albumOffset.ToString(),
            _ => _trackOffset.ToString(),
        };

    private void BeginLoader()
    {
        _loadingStartedAt = NowMs;
        if (ShouldShowLoader)
            _motion.Animate(180);
        Invalidate();
    }

    // If the first page does not fill the window, request another after painting.
    // Do not retry the same offset on every frame when the network is down.
    private void FillViewport()
    {
        if (
            !HasNextPage
            || IsFetching
            || _overlay != Overlay.None
            || _scrollLimit != 0
            || !_spotify.Connected
            || !IsHandleCreated
            || _isTestMode
            || _isMiniPlayer
        )
            return;
        int requestGeneration = _pageGeneration;
        string requestOffset = PageOffset;
        if (
            _prefetchGeneration == requestGeneration
            && _prefetchOffset == requestOffset
            && _prefetchPage == _page
        )
            return;
        _prefetchGeneration = requestGeneration;
        _prefetchOffset = requestOffset;
        _prefetchPage = _page;
        BeginInvoke(
            (Action)(
                () =>
                {
                    if (
                        !IsDisposed
                        && requestGeneration == _pageGeneration
                        && _scrollLimit == 0
                        && requestOffset == PageOffset
                    )
                        LoadMoreRows();
                }
            )
        );
    }

    private void LoadMoreRows()
    {
        if (
            !HasNextPage
            || IsFetching
            || !_spotify.Connected
            || _overlay != Overlay.None
            || _isMiniPlayer
        )
            return;
        const int stepsAhead = 6;
        if (_scroll < _scrollLimit - stepsAhead)
            return;
        if (PageItems != null)
            RunAndReport(() => ShowLoaderAsync(PageItems.LoadMoreAsync()));
        else if (_page == Page.Artist)
            RunAndReport(LoadAlbumsAsync);
        else
            RunAndReport(LoadTrackPageAsync);
    }
}
