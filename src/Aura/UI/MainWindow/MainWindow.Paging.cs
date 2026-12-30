namespace Aura;

internal sealed partial class MainWindow
{
    private int _scroll;
    private int _scrollLimit;
    private int _trackOffset;
    private bool _isLoadingTracks;
    private bool _hasMoreTracks;
    private long _loadingStartedAt;
    private bool _isLoadingPlaylists;
    private bool _hasMorePlaylists;
    private int _playlistOffset;
    private int _playlistTotal;
    private int _playlistVersion;
    private int _prefetchGeneration = -1;
    private int _prefetchOffset = -1;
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
            _likedTotal = _trackTotal;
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
                RememberLike(track, true);
        }
        else if (!_isTestMode)
            RunAndReport(() => LoadLikesAsync(batch));
        _trackOffset += count;
        _hasMoreTracks = count > 0 && result?["next"] != null;
        SaveLiked();
    }

    private bool IsFetching =>
        _page == Page.Playlists ? _isLoadingPlaylists
        : _page is Page.SavedAlbums or Page.FollowedArtists ? _isLoadingCollection
        : _page == Page.Artist ? _isLoadingAlbums
        : _isLoadingTracks;

    private bool ShouldShowLoader =>
        !_isMiniPlayer
        && _overlay == Overlay.None
        && (IsFetching || _page == Page.Devices && _isScanningDevices);

    private bool HasNextPage =>
        _page switch
        {
            Page.Playlists => _hasMorePlaylists,
            Page.SavedAlbums or Page.FollowedArtists => _collectionCursor != "",
            Page.Artist => _hasMoreAlbums,
            Page.Playlist or Page.Liked or Page.Album or Page.Search => _hasMoreTracks,
            _ => false,
        };

    private int PageOffset =>
        _page switch
        {
            Page.Playlists => _playlistOffset,
            Page.SavedAlbums => _savedAlbums.Count,
            Page.FollowedArtists => _followedArtists.Count,
            Page.Artist => _albumOffset,
            _ => _trackOffset,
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
        int requestOffset = PageOffset;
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
        if (_page == Page.Playlists)
            RunAndReport(() => LoadPlaylistsAsync(false));
        else if (_page is Page.SavedAlbums or Page.FollowedArtists)
            RunAndReport(LoadCollectionPageAsync);
        else if (_page == Page.Artist)
            RunAndReport(LoadAlbumsAsync);
        else
            RunAndReport(LoadTrackPageAsync);
    }

    private Task ReloadPlaylistsAsync() => LoadPlaylistsAsync(true);

    private async Task LoadPlaylistsAsync(bool reset)
    {
        if (!_spotify.Connected || _isLoadingPlaylists && !reset)
            return;
        int ticket = ++_playlistVersion;
        int start = reset ? 0 : _playlistOffset;
        _isLoadingPlaylists = true;
        if (_page == Page.Playlists)
            BeginLoader();
        try
        {
            var result = await _spotify.GetPlaylistPageAsync(start);
            if (ticket != _playlistVersion || IsDisposed)
                return;
            if (reset)
                _playlists.Clear();
            var known = _playlists.Select(item => item.Id).ToHashSet();
            _playlists.AddRange(result.Items.Where(m => known.Add(m.Id)));
            _playlistOffset = start + result.Count;
            _hasMorePlaylists = result.More;
            _playlistTotal = result.Total;
        }
        finally
        {
            if (ticket == _playlistVersion)
            {
                _isLoadingPlaylists = false;
                Invalidate();
            }
        }
    }

    private void ResetPlaylists()
    {
        _playlistVersion++;
        _isLoadingPlaylists = _hasMorePlaylists = false;
        _playlistOffset = _playlistTotal = 0;
        _playlists.Clear();
    }

    private bool _isLoadingCollection;

    // Albums use an offset and artists the last identifier, so both are kept as text.
    private string _collectionCursor = "";

    private Task ReloadCollectionAsync()
    {
        _isLoadingCollection = false;
        _collectionCursor = "0";
        return LoadCollectionPageAsync();
    }

    private async Task LoadCollectionPageAsync()
    {
        bool isAlbums = _page == Page.SavedAlbums;
        if (_isLoadingCollection || !isAlbums && !_spotify.CanReadFollowed)
        {
            _collectionCursor = _isLoadingCollection ? _collectionCursor : "";
            return;
        }
        int generation = _pageGeneration;
        _isLoadingCollection = true;
        BeginLoader();
        try
        {
            string path = isAlbums
                ? "me/albums?limit=50&offset=" + _collectionCursor
                : "me/following?type=artist&limit=50"
                    + (_collectionCursor == "0" ? "" : "&after=" + _collectionCursor);
            var result = await _spotify.SendAsync(path);
            if (generation != _pageGeneration || IsDisposed)
                return;
            var page = isAlbums ? result : result?["artists"];
            var rows = page?["items"] as JsonArray ?? [];
            var list = isAlbums ? _savedAlbums : _followedArtists;
            // What was there stays visible until its replacement arrives.
            if (_collectionCursor == "0")
                list.Clear();
            list.AddRange(
                rows.Select(row => isAlbums ? row?["album"] : row)
                    .Where(item => IsValidId(GetText(item, "id")))
                    .Select(item => new MediaItem(
                        GetText(item, "id"),
                        GetText(item, "name"),
                        GetImageUrl(item),
                        isAlbums ? GetArtistNames(item) : Translate("Artist"),
                        GetNumber(item, "total_tracks")
                    ))
            );
            bool hasMore = rows.Count > 0 && page?["next"] != null;
            _collectionCursor =
                !hasMore ? ""
                : isAlbums ? (int.Parse(_collectionCursor) + rows.Count).ToString()
                : GetText(page["cursors"], "after");
        }
        finally
        {
            if (generation == _pageGeneration)
            {
                _isLoadingCollection = false;
                Invalidate();
            }
        }
    }
}
