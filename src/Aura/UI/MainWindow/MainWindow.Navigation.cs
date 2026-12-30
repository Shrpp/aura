namespace Aura;

internal sealed partial class MainWindow
{
    private Page _page = Page.Home;
    private MediaItem _currentItem;
    private int _pageGeneration;

    private const int MaxHistory = 30;

    /// <summary>Pages visited before this one, with how far down each one was.</summary>
    private readonly List<PageVisit> _history = [];

    private sealed record PageVisit(Page Page, MediaItem Item, int Scroll, ArtistPageState Artist);

    private bool CanGoBack => _history.Count > 0 || _page != Page.Home;

    private void RememberPage(Page target, MediaItem item)
    {
        if (_page == target && _currentItem?.Id == item?.Id)
            return;
        if (_history.Count == MaxHistory)
            _history.RemoveAt(0);
        _history.Add(
            new(_page, _currentItem, _scroll, _page == Page.Artist ? SaveArtistPage() : null)
        );
    }

    private static bool IsListPage(Page page) => page is Page.Playlist or Page.Album or Page.Liked;

    private void Navigate(Page target, MediaItem item = null)
    {
        RememberPage(target, item);
        ShowPage(target, item);
    }

    /// <param name="visit">The earlier visit to return to, or null for a new one.</param>
    private void ShowPage(Page target, MediaItem item, PageVisit visit = null)
    {
        StartCrossfade();
        _pageShownAt = NowMs;
        if (_overlay != Overlay.None)
            CloseOverlay();
        if (_isMiniPlayer)
            ToggleMiniPlayer();
        if (_isFullScreen && target != Page.NowPlaying)
            LeaveFullScreen();
        if (_page == Page.Search)
        {
            CancelPendingSearch();
            SaveSearchState();
        }
        _isPlaylistBlocked = false;
        RememberTrackList();
        _isFilteringList = false;
        _listView = DefaultListView;
        ReadSavedGenres();
        _trackTotal = item?.Count ?? 0;
        if (target != Page.StreamCounts)
            ClearStreamKeyField();
        if (target == Page.LocalAudio)
        {
            ReadReceiverState();
            if (_receiverInstalled && _soloistExpiresAt == null)
                RunAndReport(ReadSoloistExpiryAsync);
        }
        if (
            target == Page.Home
            && _spotify.Connected
            && _currentTrack != null
            && _upcoming.Count == 0
            && !_isTestMode
        )
            RunAndReport(() => ReadQueueAsync(false));
        if (target == Page.Settings)
            OpenSettings(_settingsSection);
        if (target != Page.LocalAudio)
        {
            _receiverKeyBox.Clear();
            _receiverKeyBox.ClearUndo();
            _isEditingReceiverKey = false;
        }
        if (target == Page.Artist)
        {
            _releases.Clear();
            _artistPortraitUrl = "";
            _albumOffset = 0;
            _hasMoreAlbums = false;
            _releaseFilter = ReleaseFilter.All;
            _otherReleases.Clear();
            _isLoadingAlbums = false;
        }
        ReleaseArtistPhoto();
        _awaitedKinds.Clear();
        if ((_page == Page.Search) != (target == Page.Search))
            ToggleSearchBar();
        _page = target;
        _currentItem = item;
        _indexPreview = visit != null ? _indexPreview : 0;
        _pageGeneration++;
        _selectedIds.Clear();
        _trackOffset = _scroll = _scrollLimit = 0;
        _hasMoreTracks = _isLoadingTracks = false;
        _tracks.Clear();
        bool isRemembered = _spotify.Connected && (RestoreTrackList() || RestoreSavedLiked());
        _followLyrics = true;
        if (_page == Page.Search)
        {
            _inputBox.PlaceholderText = Translate("Song, artist or playlist");
            _inputBox.Text = _searchText;
        }
        if (_page == Page.Search)
        {
            RestoreSearchState();
            if (_submittedQuery == "")
                ScheduleSearch();
        }
        _widgets.FocusedArea = -1;
        UpdateLyricsPage();
        LayoutInputs();
        if (_inputBox.Visible)
            _inputBox.Focus();
        else
            ActiveControl = null;
        if (_spotify.Connected)
        {
            if (visit?.Artist != null)
                RestoreArtistPage(visit.Artist);
            else if (_page == Page.Artist)
                RunAndReport(LoadArtistAsync);
            if (_page is Page.Liked or Page.Playlist or Page.Album)
                RunAndReport(isRemembered ? RefreshTrackListAsync : LoadTrackPageAsync);
            // Going back shows what was there. Only a new visit asks Spotify again.
            if (visit != null && _page == Page.Playlists && _playlists.Count > 0) { }
            else if (_page == Page.Playlists && !_isLoadingPlaylists)
                RunAndReport(ReloadPlaylistsAsync);
            else if (_page is Page.SavedAlbums or Page.FollowedArtists)
                RunAndReport(ReloadCollectionAsync);
            if (_page == Page.Home)
                RefreshHome();
            if (_page == Page.Devices)
                RunAndReport(RefreshDevicesAsync);
            if (_page == Page.Queue)
                RunAndReport(RefreshQueueAsync);
        }
        if (_spotify.Connected && !_isTestMode && PageItemUri != "")
            RunAndReport(CheckPageItemAsync);
        if (visit != null && _page is not (Page.Artist or Page.Search))
            _scroll = visit.Scroll;
        Invalidate();
    }

    private void OpenSettingsPage(SettingsSection section)
    {
        _settingsSection = section;
        Navigate(Page.Settings);
    }

    private void ToggleNowPlaying()
    {
        if (_page == Page.NowPlaying)
            NavigateBack();
        else
            Navigate(Page.NowPlaying);
    }

    private void NavigateBack()
    {
        if (_history.Count == 0)
        {
            if (_page != Page.Home)
                ShowPage(Page.Home, null);
            return;
        }
        var visit = _history[^1];
        _history.RemoveAt(_history.Count - 1);
        ShowPage(visit.Page, visit.Item, visit);
    }
}
