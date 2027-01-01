namespace Aura;

internal sealed partial class MainWindow
{
    internal int ScrollTarget { get; set; }
    internal int ScrollLimit { get; set; }
    internal int TrackOffset { get; set; }
    internal bool IsLoadingTracks { get; set; }
    internal bool HasMoreTracks { get; set; }
    private long _loadingStartedAt;
    internal int PrefetchGeneration { get; set; } = -1;
    private string _prefetchOffset = "";
    private Page _prefetchPage;

    internal async Task LoadTrackPageAsync()
    {
        if (IsLoadingTracks || !Spotify.Connected)
            return;
        if (Page == Page.Search)
        {
            await SearchScreen.FetchAsync(false);
            return;
        }
        if (TrackListScreen.IsSpotifyList)
        {
            TrackListScreen.IsBlocked = true;
            MarkPlaylistSeen();
            return;
        }
        int id = PageGeneration;
        IsLoadingTracks = true;
        BeginLoader();
        try
        {
            var result = await Spotify.SendAsync(GetTrackPagePath(TrackOffset));
            if (id != PageGeneration)
                return;
            if (TrackOffset == 0)
                TrackListScreen.TracksReadAt = NowMs;
            AddTrackPage(result);
            MarkPlaylistSeen();
        }
        catch (PlaylistAccessException) when (id == PageGeneration && Page == Page.Playlist)
        {
            MarkPlaylistSeen();
            TrackListScreen.IsBlocked = true;
            HasMoreTracks = false;
        }
        catch (Exception) when (id != PageGeneration) { }
        finally
        {
            if (id == PageGeneration)
            {
                IsLoadingTracks = false;
                Invalidate();
            }
        }
    }

    /// <summary>The mark goes away once the new songs are here, or if Spotify never gives them.</summary>
    private void MarkPlaylistSeen()
    {
        if (Page == Page.Playlist)
            Library.Versions.MarkSeen(Library.FindPlaylist(CurrentItem));
    }

    internal string GetTrackPagePath(int offset)
    {
        string path = Page switch
        {
            Page.Liked => "me/tracks",
            Page.Album => "albums/" + CurrentItem.Id + "/tracks",
            _ => "playlists/" + CurrentItem.Id + "/items",
        };
        return path + "?limit=50&offset=" + offset;
    }

    internal void AddTrackPage(JsonNode result)
    {
        TrackListScreen.TrackTotal = GetNumber(result, "total", TrackListScreen.TrackTotal);
        if (Page == Page.Liked)
            LikedSongs.Total = TrackListScreen.TrackTotal;
        int count = (result?["items"] as JsonArray)?.Count ?? 0;
        var batch = SpotifyClient
            .ParseTracks(result)
            .Select(track =>
                Page == Page.Album
                    ? track with
                    {
                        Cover = CurrentItem.Cover,
                        Album = CurrentItem.Name,
                    }
                    : track
            )
            .ToList();
        if (Tracks.Count == 0)
            StartCrossfade();
        Tracks.AddRange(batch);
        if (Page == Page.Liked)
        {
            foreach (var track in batch)
                LikedSongs.Remember(track, true);
        }
        else if (!IsTestMode)
            RunAndReport(() => LikedSongs.LoadAsync(batch));
        TrackOffset += count;
        HasMoreTracks = count > 0 && result?["next"] != null;
        TrackListScreen.SaveLiked();
    }

    /// <summary>The list of the user in this page, or null in the other pages.</summary>
    internal ItemList PageItems =>
        Page switch
        {
            Page.Playlists => Library.Playlists,
            Page.SavedAlbums => Library.Albums,
            Page.FollowedArtists => Library.Artists,
            _ => null,
        };

    private async Task ReloadPageItemsAsync()
    {
        var items = PageItems;
        await ShowLoaderAsync(items.ReloadAsync());
        if (items == Library.Playlists)
            await CollectionScreen.ReadAllPlaylistsAsync();
    }

    private async Task ShowLoaderAsync(Task loading)
    {
        if (!loading.IsCompleted)
            BeginLoader();
        await loading;
    }

    internal bool IsFetching =>
        PageItems != null ? PageItems.IsLoading
        : Page == Page.Artist ? ArtistScreen.IsLoadingAlbums
        : Page == Page.Releases ? Releases.IsLoading
        : Page == Page.Duplicates ? DuplicatesScreen.Remover.IsLoading
        : IsLoadingTracks;

    private bool ShouldShowLoader =>
        !IsMiniPlayer
        && OpenOverlay == Overlay.None
        && (IsFetching || Page == Page.Devices && Output.IsScanning);

    private bool HasNextPage =>
        Page switch
        {
            Page.Playlists or Page.SavedAlbums or Page.FollowedArtists => PageItems.HasMore,
            Page.Artist => ArtistScreen.HasMoreAlbums,
            Page.Playlist or Page.Liked or Page.Album or Page.Search => HasMoreTracks,
            _ => false,
        };

    /// <summary>Where the next page starts. Some lists do not use numbers.</summary>
    private string PageOffset =>
        Page switch
        {
            Page.Playlists or Page.SavedAlbums or Page.FollowedArtists => PageItems.Next,
            Page.Artist => ArtistScreen.AlbumOffset.ToString(),
            _ => TrackOffset.ToString(),
        };

    internal void BeginLoader()
    {
        _loadingStartedAt = NowMs;
        if (ShouldShowLoader)
            Motion.Animate(180);
        Invalidate();
    }

    // If the first page does not fill the window, request another after painting.
    // Do not retry the same offset on every frame when the network is down.
    private void FillViewport()
    {
        if (
            !HasNextPage
            || IsFetching
            || OpenOverlay != Overlay.None
            || ScrollLimit != 0
            || !Spotify.Connected
            || !IsHandleCreated
            || IsTestMode
            || IsMiniPlayer
        )
            return;
        int requestGeneration = PageGeneration;
        string requestOffset = PageOffset;
        if (
            PrefetchGeneration == requestGeneration
            && _prefetchOffset == requestOffset
            && _prefetchPage == Page
        )
            return;
        PrefetchGeneration = requestGeneration;
        _prefetchOffset = requestOffset;
        _prefetchPage = Page;
        BeginInvoke(
            (Action)(
                () =>
                {
                    if (
                        !IsDisposed
                        && requestGeneration == PageGeneration
                        && ScrollLimit == 0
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
            || !Spotify.Connected
            || OpenOverlay != Overlay.None
            || IsMiniPlayer
        )
            return;
        const int stepsAhead = 6;
        if (ScrollTarget < ScrollLimit - stepsAhead)
            return;
        if (PageItems != null)
            RunAndReport(() => ShowLoaderAsync(PageItems.LoadMoreAsync()));
        else if (Page == Page.Artist)
            RunAndReport(ArtistScreen.LoadAlbumsAsync);
        else
            RunAndReport(LoadTrackPageAsync);
    }
}
