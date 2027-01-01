namespace Aura;

internal sealed partial class MainWindow
{
    internal Page Page { get; set; } = Page.Home;
    internal MediaItem CurrentItem { get; set; }
    internal int PageGeneration { get; set; }

    private const int MaxHistory = 30;

    /// <summary>Pages visited before this one, with how far down each one was.</summary>
    internal List<PageVisit> History { get; } = [];

    internal sealed record PageVisit(
        Page Page,
        MediaItem Item,
        int Scroll,
        ArtistScreen.ArtistPageState Artist
    );

    internal bool CanGoBack => History.Count > 0 || Page != Page.Home;

    private void RememberPage(Page target, MediaItem item)
    {
        if (Page == target && CurrentItem?.Id == item?.Id)
            return;
        if (History.Count == MaxHistory)
            History.RemoveAt(0);
        History.Add(
            new(Page, CurrentItem, ScrollTarget, Page == Page.Artist ? ArtistScreen.Save() : null)
        );
    }

    internal static bool IsListPage(Page page) => page is Page.Playlist or Page.Album or Page.Liked;

    internal void Navigate(Page target, MediaItem item = null)
    {
        RememberPage(target, item);
        ShowPage(target, item);
    }

    /// <param name="visit">The earlier visit to return to, or null for a new one.</param>
    private void ShowPage(Page target, MediaItem item, PageVisit visit = null)
    {
        StartCrossfade();
        _pageShownAt = NowMs;
        if (OpenOverlay != Overlay.None)
            CloseOverlay();
        if (IsMiniPlayer)
            MiniPlayer.Toggle();
        if (IsFullScreen && target != Page.NowPlaying)
            LeaveFullScreen();
        if (Page == Page.Search)
        {
            SearchScreen.CancelPending();
            SearchScreen.SaveState();
        }
        if (Page == Page.Duplicates)
            DuplicatesScreen.Remover.Cancel();
        TrackListScreen.IsBlocked = false;
        TrackListScreen.Remember();
        TrackListScreen.IsFilteringList = false;
        TrackListScreen.ListView = TrackListScreen.DefaultListView;
        TrackListScreen.TrackTotal = item?.Count ?? 0;
        if (target != Page.StreamCounts)
            StreamCountsScreen.ClearKeyField();
        if (target == Page.LocalAudio)
        {
            SoloistScreen.ReadReceiverState();
            if (SoloistScreen.ReceiverInstalled && SoloistScreen.SoloistExpiresAt == null)
                RunAndReport(SoloistScreen.ReadSoloistExpiryAsync);
        }
        if (
            target == Page.Home
            && Spotify.Connected
            && Player.CurrentTrack != null
            && Player.Upcoming.Count == 0
            && !IsTestMode
        )
            RunAndReport(() => Player.ReadQueueAsync(false));
        if (target == Page.Settings)
            SettingsScreen.Open(SettingsScreen.Section);
        if (target != Page.LocalAudio)
        {
            SoloistScreen.ReceiverKeyBox.Clear();
            SoloistScreen.ReceiverKeyBox.ClearUndo();
            SoloistScreen.IsEditingReceiverKey = false;
        }
        if (target == Page.Artist)
        {
            ArtistScreen.Releases.Clear();
            ArtistScreen.PortraitUrl = "";
            ArtistScreen.AlbumOffset = 0;
            ArtistScreen.HasMoreAlbums = false;
            ArtistScreen.ShownKind = ArtistScreen.ReleaseFilter.All;
            ArtistScreen.OtherReleases.Clear();
            ArtistScreen.IsLoadingAlbums = false;
        }
        ArtistScreen.ReleasePhoto();
        _awaitedKinds.Clear();
        if ((Page == Page.Search) != (target == Page.Search))
            TopBar.ToggleSearchBar();
        Page = target;
        CurrentItem = item;
        CollectionScreen.IndexPreview = visit != null ? CollectionScreen.IndexPreview : 0;
        PageGeneration++;
        TrackListScreen.SelectedIds.Clear();
        TrackOffset = ScrollTarget = ScrollLimit = 0;
        HasMoreTracks = IsLoadingTracks = false;
        Tracks.Clear();
        // What this PC remembers of a playlist that changed is old.
        if (Page == Page.Playlist && Library.Versions.IsChanged(Library.FindPlaylist(item)))
            TrackListScreen.TrackLists.Remove(TrackListScreen.GetListKey(Page, item));
        bool isRemembered = Spotify.Connected && TrackListScreen.Restore();
        NowPlayingScreen.FollowLyrics = true;
        if (Page == Page.Search)
        {
            InputBox.PlaceholderText = Translate("Song, artist or playlist");
            InputBox.Text = SearchScreen.SearchText;
        }
        if (Page == Page.Search)
        {
            if (!IsTestMode)
                RunAndReport(KnownMusic.LoadAsync);
            SearchScreen.RestoreState();
            if (SearchScreen.SubmittedQuery == "")
                SearchScreen.Schedule();
        }
        Widgets.FocusedArea = -1;
        NowPlayingScreen.UpdateLyricsPage();
        LayoutInputs();
        if (InputBox.Visible)
            InputBox.Focus();
        else
            ActiveControl = null;
        if (Spotify.Connected)
        {
            if (visit?.Artist != null)
                ArtistScreen.Restore(visit.Artist);
            else if (Page == Page.Artist)
                RunAndReport(ArtistScreen.LoadAsync);
            if (Page is Page.Liked or Page.Playlist or Page.Album)
                RunAndReport(async () =>
                {
                    int generation = PageGeneration;
                    isRemembered = isRemembered || await TrackListScreen.RestoreSavedLikedAsync();
                    if (generation != PageGeneration)
                        return;
                    await (isRemembered ? TrackListScreen.RefreshAsync() : LoadTrackPageAsync());
                    if (Page == Page.Liked && HasMoreTracks && !IsTestMode)
                        await LikedReader.ReadAsync();
                });
            // Going back shows what was there. Only a new visit asks Spotify again.
            if (visit != null && Page == Page.Playlists && Library.Playlists.Items.Count > 0) { }
            else if (PageItems != null && (Page != Page.Playlists || !PageItems.IsLoading))
                RunAndReport(ReloadPageItemsAsync);
            if (Page == Page.Home)
                HomeScreen.Refresh();
            if (Page == Page.Releases)
                ReleasesScreen.Load();
            if (Page == Page.Duplicates)
                DuplicatesScreen.Load();
            if (Page == Page.Devices)
                RunAndReport(Output.RefreshAsync);
            if (Page == Page.Queue)
                RunAndReport(Player.RefreshQueueAsync);
        }
        if (Spotify.Connected && !IsTestMode)
            CheckPageItem();
        if (visit != null && Page is not (Page.Artist or Page.Search))
            ScrollTarget = visit.Scroll;
        Invalidate();
    }

    internal void OpenSettingsPage(SettingsScreen.SettingsSection section)
    {
        SettingsScreen.Section = section;
        Navigate(Page.Settings);
    }

    internal void ToggleNowPlaying()
    {
        if (Page == Page.NowPlaying)
            NavigateBack();
        else
            Navigate(Page.NowPlaying);
    }

    /// <summary>Nobody can go back to something that no longer exists.</summary>
    internal void LeaveItem(string id)
    {
        History.RemoveAll(visit => visit.Item?.Id == id);
        if (CurrentItem?.Id == id)
            NavigateBack();
    }

    internal void NavigateBack()
    {
        if (History.Count == 0)
        {
            if (Page != Page.Home)
                ShowPage(Page.Home, null);
            return;
        }
        PageVisit visit = History[^1];
        History.RemoveAt(History.Count - 1);
        ShowPage(visit.Page, visit.Item, visit);
    }
}
