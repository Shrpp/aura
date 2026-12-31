namespace Aura;

/// <summary>Searches while the user types, and shows songs, artists and playlists.</summary>
internal sealed partial class SearchScreen(MainWindow window) : AppScreen(window)
{
    internal string SearchText { get; set; } = "";
    internal string SubmittedQuery { get; set; } = "";
    internal System.Windows.Forms.Timer Timer { get; } = new() { Interval = 180 };
    private CancellationTokenSource _searchRequest;
    internal SearchFilter Filter { get; set; }
    internal List<MediaItem> FoundArtists { get; } = [];
    internal List<MediaItem> FoundPlaylists { get; } = [];
    internal List<MediaItem> FoundAlbums { get; } = [];
    private readonly List<Song> _foundTracks = [];
    private readonly int[] Scrolls = new int[5];
    internal int[] Offsets { get; } = new int[5];
    private readonly bool[] HasMore = new bool[5];
    private const float SearchHeaderHeight = 64;

    internal async Task SubmitAsync()
    {
        Timer.Stop();
        if (
            Window.Page != Page.Search
            || Window.IsLoadingTracks
            || string.IsNullOrWhiteSpace(SearchText)
        )
            return;
        if (!Spotify.Connected)
        {
            ShowToast(Translate("Connect Spotify to search for music."));
            return;
        }
        SearchFilter selected = Filter;
        Clear();
        Filter = selected;
        SubmittedQuery = SearchText.Trim();
        Interpret();
        Window.PageGeneration++;
        Window.HasMoreTracks = false;
        Window.Tracks.Clear();
        Window.ScrollTarget = Window.ScrollLimit = Window.TrackOffset = 0;
        if (Intent?.IsMine == true)
        {
            await FindInLikedAsync();
            return;
        }
        await FetchAsync(true);
        await RetryLiterallyAsync();
    }

    internal void Initialize()
    {
        Timer.Tick += (s, e) =>
        {
            Timer.Stop();
            if (Window.Page == Page.Search && !IsDisposed && Spotify.Connected)
                RunAndReport(SubmitAsync);
        };
    }

    internal void Schedule()
    {
        Timer.Stop();
        if (
            Window.Page == Page.Search
            && Spotify.Connected
            && !string.IsNullOrWhiteSpace(SearchText)
        )
            Timer.Start();
    }

    internal void CancelPending()
    {
        Timer.Stop();
        if (_searchRequest != null)
        {
            if (Window.Tracks.Count == 0 && FoundArtists.Count == 0 && FoundPlaylists.Count == 0)
                SubmittedQuery = "";
            var pending = _searchRequest;
            _searchRequest = null;
            pending.Cancel();
        }
    }

    internal enum SearchFilter
    {
        All,
        Songs,
        Artists,
        Playlists,
        Albums,
    }

    internal int SearchCategory => Filter == SearchFilter.All ? 1 : (int)Filter;

    internal void Clear()
    {
        Filter = SearchFilter.All;
        SubmittedQuery = "";
        FoundArtists.Clear();
        FoundPlaylists.Clear();
        FoundAlbums.Clear();
        ForgetInterpretation();
        _foundTracks.Clear();
        Array.Clear(Scrolls);
        Array.Clear(Offsets);
        Array.Clear(HasMore);
    }

    internal void OnTextChanged()
    {
        if (SearchText == Window.InputBox.Text)
            return;
        if (MainWindow.ParseLink(Window.InputBox.Text) is var (kind, id))
        {
            // Clearing the field first starts a new page, which the link then replaces.
            Window.InputBox.Text = "";
            RunAndReport(() => Window.OpenLinkAsync(kind, id));
            return;
        }
        SearchText = Window.InputBox.Text;
        Window.PageGeneration++;
        CancelPending();
        Window.IsLoadingTracks = false;
        Window.ScrollTarget = Window.ScrollLimit = Window.TrackOffset = 0;
        Window.HasMoreTracks = false;
        Window.Tracks.Clear();
        SearchFilter current = _filterBefore ?? Filter;
        _isLiteral = false;
        Clear();
        if (!string.IsNullOrWhiteSpace(SearchText))
            Filter = current;
        Schedule();
        Invalidate();
    }

    internal void SaveState()
    {
        Scrolls[(int)Filter] = Window.ScrollTarget;
        _foundTracks.Clear();
        _foundTracks.AddRange(Window.Tracks);
    }

    internal void RestoreState()
    {
        Window.Tracks.AddRange(_foundTracks);
        Window.ScrollTarget = Scrolls[(int)Filter];
        Window.TrackOffset = Offsets[SearchCategory];
        Window.HasMoreTracks = HasMore[SearchCategory];
    }

    internal void SetSearchFilter(SearchFilter target)
    {
        if (Filter == target)
            return;
        Scrolls[(int)Filter] = Window.ScrollTarget;
        Filter = target;
        Window.ScrollTarget = Scrolls[(int)Filter];
        Window.ScrollLimit = 0;
        Window.PrefetchGeneration = -1;
        Window.TrackOffset = Offsets[SearchCategory];
        Window.HasMoreTracks = HasMore[SearchCategory];
        Window.SnapScroll();
        Widgets.FocusedArea = -1;
        Window.ActiveControl = null;
        Invalidate();
    }

    internal static void AddSearchMatches(
        JsonNode section,
        List<MediaItem> found,
        SearchFilter kind
    )
    {
        var known = found.Select(item => item.Id).ToHashSet();
        foreach (var t in section?["items"] as JsonArray ?? new())
        {
            string id = GetText(t, "id");
            string title = GetText(t, "name");
            if (!IsValidId(id) || title == "" || !known.Add(id))
                continue;
            string owner = GetText(t["owner"], "display_name");
            found.Add(
                new(
                    id,
                    title,
                    GetImageUrl(t),
                    kind == SearchFilter.Artists ? Translate("Artist")
                        : kind == SearchFilter.Albums ? GetArtistNames(t)
                        : owner == "" ? "Playlist"
                        : Translate("By") + " " + owner,
                    OwnerId: GetText(t["owner"], "id")
                )
            );
        }
    }

    internal async Task FetchAsync(bool all)
    {
        if (Window.IsLoadingTracks || Window.Page != Page.Search || SubmittedQuery == "")
            return;
        int requestGeneration = Window.PageGeneration;
        int currentCategory = SearchCategory;
        string type =
            all ? "track,artist,playlist,album"
            : currentCategory == 1 ? "track"
            : currentCategory == 2 ? "artist"
            : currentCategory == 3 ? "playlist"
            : "album";
        int start = all ? 0 : Offsets[currentCategory];
        if (start > 990)
            return;
        using var request = _searchRequest = new CancellationTokenSource();
        Window.IsLoadingTracks = true;
        Window.BeginLoader();
        try
        {
            var result = await Spotify.SendAsync(
                "search?type="
                    + type
                    + "&limit=10&q="
                    + Uri.EscapeDataString(RequestQuery)
                    + "&offset="
                    + start,
                cancellationToken: request.Token
            );
            if (
                requestGeneration != Window.PageGeneration
                || IsDisposed
                || request.IsCancellationRequested
            )
                return;
            for (int category = 1; category <= 4; category++)
            {
                if (!all && currentCategory != category)
                    continue;
                var section = result?[
                    category == 1 ? "tracks"
                    : category == 2 ? "artists"
                    : category == 3 ? "playlists"
                    : "albums"
                ];
                int size = (section?["items"] as JsonArray)?.Count ?? 0;
                if (category == 1)
                {
                    var known = Window.Tracks.Select(track => track.Id).ToHashSet();
                    var batch = SpotifyClient
                        .ParseTracks(section)
                        .Where(track => known.Add(track.Id))
                        .ToArray();
                    Window.Tracks.AddRange(batch);
                    if (!IsTestMode && batch.Length > 0)
                        RunAndReport(() => LikedSongs.LoadAsync(batch));
                }
                else
                    AddSearchMatches(
                        section,
                        GetMatches((SearchFilter)category),
                        (SearchFilter)category
                    );
                // Spotify includes null entries in some pages. The cursor counts them all.
                Offsets[category] = start + size;
                HasMore[category] = size > 0 && section?["next"] != null && start + size <= 990;
            }
            Window.TrackOffset = Offsets[SearchCategory];
            Window.HasMoreTracks = HasMore[SearchCategory];
        }
        catch (Exception)
            when (request.IsCancellationRequested
                || IsDisposed
                || requestGeneration != Window.PageGeneration
            ) { }
        finally
        {
            if (ReferenceEquals(_searchRequest, request))
                _searchRequest = null;
            if (requestGeneration == Window.PageGeneration && !IsDisposed)
            {
                Window.IsLoadingTracks = false;
                Invalidate();
            }
        }
    }

    private void DrawFilterBar(float y)
    {
        float x = ContentLeft;
        (string Name, SearchFilter Kind)[] filters =
        [
            (Translate("All"), SearchFilter.All),
            (Translate("Songs"), SearchFilter.Songs),
            (Translate("Artists"), SearchFilter.Artists),
            (Translate("Albums"), SearchFilter.Albums),
            ("Playlists", SearchFilter.Playlists),
        ];
        foreach (var (name, kind) in filters)
            x = Widgets.DrawTab(name, x, y, Filter == kind, () => SetSearchFilter(kind));
    }

    private List<MediaItem> GetMatches(SearchFilter kind) =>
        kind switch
        {
            SearchFilter.Artists => FoundArtists,
            SearchFilter.Albums => FoundAlbums,
            _ => FoundPlaylists,
        };

    private void OpenSearchMatch(MediaItem item, SearchFilter kind)
    {
        RememberFound(
            kind switch
            {
                SearchFilter.Artists => new(Artist: item),
                SearchFilter.Albums => new(Album: item),
                _ => new(Playlist: item),
            }
        );
        if (kind == SearchFilter.Artists)
            Window.OpenArtist(item);
        else
            Navigate(kind == SearchFilter.Albums ? Page.Album : Page.Playlist, item);
    }

    private void DrawSearchTile(
        MediaItem item,
        SearchFilter kind,
        float x,
        float y,
        float width,
        float height
    )
    {
        if (!Window.IsInViewport(y, height))
            return;
        bool isHovered = Widgets.AddHitArea(x, y, width, height, () => OpenSearchMatch(item, kind));
        float hover = Widgets.GetHoverAmount(isHovered);
        Window.DrawRowHighlight(x, y, width, height, .08f * hover);
        float size = height - 14;
        if (kind == SearchFilter.Artists)
            DrawRoundCover(item.Cover, x, y + 7, size);
        else
            DrawCover(item.Cover, x, y + 7, size, Icons.Library);
        float textX = x + size + 16;
        Canvas.DrawLabel(
            item.Name,
            textX,
            y + height / 2 - 21,
            width - size - 24,
            22,
            15,
            InkColor,
            1
        );
        Canvas.DrawLabel(
            item.Info,
            textX,
            y + height / 2 + 1,
            width - size - 24,
            19,
            13,
            MutedColor
        );
    }

    internal void DrawRoundCover(string url, float x, float y, float size)
    {
        var bitmap = string.IsNullOrEmpty(url) ? null : Window.CoverStore.Find(url);
        if (bitmap == null)
        {
            Canvas.FillRoundedRect(x, y, size, size, Shade(0x1b1b1b), size / 2);
            Canvas.DrawIcon(Icons.Person, x + size / 2, y + size / 2, size * .36f, Shade(0x707070));
            return;
        }
        Canvas.DrawPicture(bitmap, x, y, size, size, size / 2);
    }

    internal void Draw()
    {
        bool isLists = Filter is not (SearchFilter.All or SearchFilter.Songs);
        var matches = GetMatches(Filter);
        const float tileHeight = 64;
        bool isWaiting = Timer.Enabled || Window.IsLoadingTracks;
        bool hasResults = SubmittedQuery != "" && !Timer.Enabled;
        float listHeight =
            !hasResults ? 0
            : isLists ? matches.Count * tileHeight
            : Window.Tracks.Count * MainWindow.ScrollStep;
        bool hasSide = Filter == SearchFilter.All && FoundPlaylists.Count + FoundArtists.Count > 0;
        const int sideItems = 10;
        const float sideTitleHeight = 40;
        const float sideGap = 36;
        (List<MediaItem> Items, SearchFilter Kind)[] allLists =
        [
            (FoundArtists, SearchFilter.Artists),
            (FoundPlaylists, SearchFilter.Playlists),
        ];
        var sideLists = allLists.Where(list => list.Items.Count > 0).ToArray();
        // Artists and playlists get a column each when there is room. Otherwise they share one.
        bool hasColumns = ContentWidth >= 1000 && sideLists.Length == 2;
        int sideShown = hasColumns || sideLists.Length == 1 ? sideItems : sideItems / 2;
        float GetSideHeight(List<MediaItem> list) =>
            sideTitleHeight + Math.Min(sideShown, list.Count) * tileHeight + 28;
        float sideHeight =
            !hasSide ? 0
            : hasColumns ? sideLists.Max(list => GetSideHeight(list.Items))
            : sideLists.Sum(list => GetSideHeight(list.Items));
        bool offersRecent =
            SubmittedQuery == "" && !isWaiting && SearchText == "" && RecentSearches.Count > 0;
        if (offersRecent)
            listHeight = HomeScreen.SectionTitleHeight + RecentSearches.Count * RecentSearchHeight;
        float noteHeight = hasResults && HasInterpretation ? InterpretationHeight : 0;
        float contentHeight =
            SearchHeaderHeight + noteHeight + Math.Max(listHeight, sideHeight) + 44;
        float y = Window.BeginScroll(contentHeight, SearchHeaderHeight - 12) + SearchHeaderHeight;
        if (noteHeight > 0)
            DrawInterpretation(y);
        y += noteHeight;
        if (offersRecent)
            DrawRecentSearches(y);
        else if (hasResults && isLists)
            for (int i = 0; i < matches.Count; i++)
                DrawSearchTile(
                    matches[i],
                    Filter,
                    ContentLeft,
                    y + i * tileHeight,
                    ContentWidth,
                    tileHeight
                );
        else if (hasResults)
        {
            float sideWidth = Math.Clamp(ContentWidth * (hasColumns ? .23f : .32f), 220, 340);
            int columns =
                !hasSide ? 0
                : hasColumns ? 2
                : 1;
            Window.TrackListScreen.DrawTrackTable(
                Window.Tracks,
                ContentLeft,
                y,
                ContentWidth - columns * (sideWidth + sideGap),
                index =>
                    RunAndReport(() =>
                        Window.TrackListScreen.PlayFromListAsync(
                            Window.Tracks[index],
                            Window.Tracks,
                            index
                        )
                    ),
                true
            );
            float sideX = ContentRight - columns * sideWidth - (columns - 1) * sideGap;
            float sideY = y - 8;
            foreach (var (items, kind) in hasSide ? sideLists : [])
            {
                Widgets.DrawTab(
                    kind == SearchFilter.Artists ? Translate("Artists") : "Playlists",
                    sideX,
                    sideY,
                    false,
                    () => SetSearchFilter(kind),
                    17
                );
                for (int i = 0; i < Math.Min(sideShown, items.Count); i++)
                    DrawSearchTile(
                        items[i],
                        kind,
                        sideX,
                        sideY + sideTitleHeight + i * tileHeight,
                        sideWidth,
                        tileHeight
                    );
                if (hasColumns)
                    sideX += sideWidth + sideGap;
                else
                    sideY += GetSideHeight(items);
            }
        }
        bool isEmpty = hasResults && listHeight == 0;
        if (isWaiting && (isEmpty || !hasResults))
            Window.DrawSkeletonRows(y, 7);
        else if (isEmpty && !Window.DrawLimitNotice("search", y))
            Window.DrawHintText(Translate("No results with that name."), y);
        Window.EndScroll();
        // Stays in place while the results move under it.
        DrawFilterBar(MainWindow.TopBarHeight + 6);
        if (offersRecent)
            return;
        if (SubmittedQuery == "" && !isWaiting)
            Window.DrawEmptyState(
                Translate("What do you want to hear?"),
                Spotify.Connected || IsTestMode
                    ? Translate("Type to search songs, artists and playlists.")
                    : Translate("Connect your account to search."),
                Translate("Connect Spotify"),
                Spotify.Connected || IsTestMode ? null : Window.GuideScreen.OpenWelcome,
                SearchHeaderHeight + MainWindow.TopBarHeight
            );
    }
}
