namespace Aura;

internal sealed partial class MainWindow
{
    private string _searchText = "";
    private string _submittedQuery = "";
    private readonly System.Windows.Forms.Timer _searchTimer = new() { Interval = 180 };
    private CancellationTokenSource _searchRequest;
    private SearchFilter _searchFilter;
    private readonly List<MediaItem> _foundArtists = [];
    private readonly List<MediaItem> _foundPlaylists = [];
    private readonly List<Song> _foundTracks = [];
    private readonly int[] _searchScrolls = new int[4];
    private readonly int[] _searchOffsets = new int[4];
    private readonly bool[] _searchHasMore = new bool[4];
    private bool _isPlaylistBlocked;

    private async Task SubmitSearchAsync()
    {
        _searchTimer.Stop();
        if (_page != Page.Search || _isLoadingTracks || string.IsNullOrWhiteSpace(_searchText))
            return;
        if (!_spotify.Connected)
        {
            ShowToast(Translate("Connect Spotify to search for music."));
            return;
        }
        SearchFilter selected = _searchFilter;
        ClearSearch();
        _searchFilter = selected;
        _submittedQuery = _searchText.Trim();
        _pageGeneration++;
        _hasMoreTracks = false;
        _tracks.Clear();
        _scroll = _scrollLimit = _trackOffset = 0;
        await FetchSearchAsync(true);
    }

    private void InitializeSearch()
    {
        _searchTimer.Tick += (s, e) =>
        {
            _searchTimer.Stop();
            if (_page == Page.Search && !IsDisposed && _spotify.Connected)
                RunAndReport(SubmitSearchAsync);
        };
    }

    private void ScheduleSearch()
    {
        _searchTimer.Stop();
        if (_page == Page.Search && _spotify.Connected && !string.IsNullOrWhiteSpace(_searchText))
            _searchTimer.Start();
    }

    private void CancelPendingSearch()
    {
        _searchTimer.Stop();
        if (_searchRequest != null)
        {
            if (_tracks.Count == 0 && _foundArtists.Count == 0 && _foundPlaylists.Count == 0)
                _submittedQuery = "";
            var pending = _searchRequest;
            _searchRequest = null;
            pending.Cancel();
        }
    }

    private enum SearchFilter
    {
        All,
        Songs,
        Artists,
        Playlists,
    }

    private int SearchCategory => _searchFilter == SearchFilter.All ? 1 : (int)_searchFilter;

    private void ClearSearch()
    {
        _searchFilter = SearchFilter.All;
        _submittedQuery = "";
        _foundArtists.Clear();
        _foundPlaylists.Clear();
        _foundTracks.Clear();
        Array.Clear(_searchScrolls);
        Array.Clear(_searchOffsets);
        Array.Clear(_searchHasMore);
    }

    private void OnSearchTextChanged()
    {
        if (_searchText == _inputBox.Text)
            return;
        if (ParseLink(_inputBox.Text) is var (kind, id))
        {
            // Clearing the field first starts a new page, which the link then replaces.
            _inputBox.Text = "";
            RunAndReport(() => OpenLinkAsync(kind, id));
            return;
        }
        _searchText = _inputBox.Text;
        _pageGeneration++;
        CancelPendingSearch();
        _isLoadingTracks = false;
        _scroll = _scrollLimit = _trackOffset = 0;
        _hasMoreTracks = false;
        _tracks.Clear();
        SearchFilter current = _searchFilter;
        ClearSearch();
        if (!string.IsNullOrWhiteSpace(_searchText))
            _searchFilter = current;
        ScheduleSearch();
        Invalidate();
    }

    private void SaveSearchState()
    {
        _searchScrolls[(int)_searchFilter] = _scroll;
        _foundTracks.Clear();
        _foundTracks.AddRange(_tracks);
    }

    private void RestoreSearchState()
    {
        _tracks.AddRange(_foundTracks);
        _scroll = _searchScrolls[(int)_searchFilter];
        _trackOffset = _searchOffsets[SearchCategory];
        _hasMoreTracks = _searchHasMore[SearchCategory];
    }

    private void SetSearchFilter(SearchFilter target)
    {
        if (_searchFilter == target)
            return;
        _searchScrolls[(int)_searchFilter] = _scroll;
        _searchFilter = target;
        _scroll = _searchScrolls[(int)_searchFilter];
        _scrollLimit = 0;
        _prefetchGeneration = -1;
        _trackOffset = _searchOffsets[SearchCategory];
        _hasMoreTracks = _searchHasMore[SearchCategory];
        SnapScroll();
        _widgets.FocusedArea = -1;
        ActiveControl = null;
        Invalidate();
    }

    private static void AddSearchMatches(JsonNode section, List<MediaItem> found, bool artists)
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
                    artists ? Translate("Artist")
                        : owner == "" ? "Playlist"
                        : Translate("By") + " " + owner
                )
            );
        }
    }

    private async Task FetchSearchAsync(bool all)
    {
        if (_isLoadingTracks || _page != Page.Search || _submittedQuery == "")
            return;
        int requestGeneration = _pageGeneration;
        int currentCategory = SearchCategory;
        string type =
            all ? "track,artist,playlist"
            : currentCategory == 1 ? "track"
            : currentCategory == 2 ? "artist"
            : "playlist";
        int start = all ? 0 : _searchOffsets[currentCategory];
        if (start > 990)
            return;
        using var request = _searchRequest = new CancellationTokenSource();
        _isLoadingTracks = true;
        BeginLoader();
        try
        {
            var result = await _spotify.SendAsync(
                "search?type="
                    + type
                    + "&limit=10&q="
                    + Uri.EscapeDataString(_submittedQuery)
                    + "&offset="
                    + start,
                cancellationToken: request.Token
            );
            if (
                requestGeneration != _pageGeneration
                || IsDisposed
                || request.IsCancellationRequested
            )
                return;
            for (int category = 1; category <= 3; category++)
            {
                if (!all && currentCategory != category)
                    continue;
                var section = result?[
                    category == 1 ? "tracks"
                    : category == 2 ? "artists"
                    : "playlists"
                ];
                int size = (section?["items"] as JsonArray)?.Count ?? 0;
                if (category == 1)
                {
                    var known = _tracks.Select(track => track.Id).ToHashSet();
                    var batch = SpotifyClient
                        .ParseTracks(section)
                        .Where(track => known.Add(track.Id))
                        .ToArray();
                    _tracks.AddRange(batch);
                    if (!_isTestMode && batch.Length > 0)
                        RunAndReport(() => _likedSongs.LoadAsync(batch));
                }
                else
                    AddSearchMatches(
                        section,
                        category == 2 ? _foundArtists : _foundPlaylists,
                        category == 2
                    );
                // Spotify includes null entries in some pages. The cursor counts them all.
                _searchOffsets[category] = start + size;
                _searchHasMore[category] =
                    size > 0 && section?["next"] != null && start + size <= 990;
            }
            _trackOffset = _searchOffsets[SearchCategory];
            _hasMoreTracks = _searchHasMore[SearchCategory];
        }
        catch (Exception)
            when (request.IsCancellationRequested
                || IsDisposed
                || requestGeneration != _pageGeneration
            ) { }
        finally
        {
            if (ReferenceEquals(_searchRequest, request))
                _searchRequest = null;
            if (requestGeneration == _pageGeneration && !IsDisposed)
            {
                _isLoadingTracks = false;
                Invalidate();
            }
        }
    }

    private void DrawFilterBar(float y)
    {
        float x = _contentLeft;
        (string Name, SearchFilter Kind)[] filters =
        [
            (Translate("All"), SearchFilter.All),
            (Translate("Songs"), SearchFilter.Songs),
            (Translate("Artists"), SearchFilter.Artists),
            ("Playlists", SearchFilter.Playlists),
        ];
        foreach (var (name, kind) in filters)
            x = _widgets.DrawTab(name, x, y, _searchFilter == kind, () => SetSearchFilter(kind));
    }

    private void OpenSearchMatch(MediaItem item, bool isArtist)
    {
        RememberSearch();
        if (isArtist)
            OpenArtist(item);
        else
            Navigate(Page.Playlist, item);
    }

    private void DrawSearchTile(
        MediaItem item,
        bool isArtist,
        float x,
        float y,
        float width,
        float height
    )
    {
        if (!IsInViewport(y, height))
            return;
        bool isHovered = _widgets.AddHitArea(x, y, width, height, () =>
            OpenSearchMatch(item, isArtist)
        );
        float hover = _widgets.GetHoverAmount(isHovered);
        DrawRowHighlight(x, y, width, height, .08f * hover);
        float size = height - 14;
        if (isArtist)
            DrawRoundCover(item.Cover, x, y + 7, size);
        else
            DrawCover(item.Cover, x, y + 7, size, Icons.Library);
        float textX = x + size + 16;
        _canvas.DrawLabel(
            item.Name,
            textX,
            y + height / 2 - 21,
            width - size - 24,
            22,
            15,
            InkColor,
            1
        );
        _canvas.DrawLabel(
            item.Info,
            textX,
            y + height / 2 + 1,
            width - size - 24,
            19,
            13,
            MutedColor
        );
    }

    private void DrawRoundCover(string url, float x, float y, float size)
    {
        var bitmap = string.IsNullOrEmpty(url) ? null : FindCover(url);
        if (bitmap == null)
        {
            _canvas.FillRoundedRect(x, y, size, size, Shade(0x1b1b1b), size / 2);
            _canvas.DrawIcon(
                Icons.Person,
                x + size / 2,
                y + size / 2,
                size * .36f,
                Shade(0x707070)
            );
            return;
        }
        _canvas.DrawPicture(bitmap, x, y, size, size, size / 2);
    }

    private const float SearchHeaderHeight = 64;

    private void DrawSearchPage()
    {
        bool isLists = _searchFilter is SearchFilter.Artists or SearchFilter.Playlists;
        bool showsArtists = _searchFilter == SearchFilter.Artists;
        var matches = showsArtists ? _foundArtists : _foundPlaylists;
        const float tileHeight = 64;
        bool isWaiting = _searchTimer.Enabled || _isLoadingTracks;
        bool hasResults = _submittedQuery != "" && !_searchTimer.Enabled;
        float listHeight =
            !hasResults ? 0
            : isLists ? matches.Count * tileHeight
            : _tracks.Count * ScrollStep;
        bool hasSide =
            _searchFilter == SearchFilter.All && _foundPlaylists.Count + _foundArtists.Count > 0;
        const int sideItems = 10;
        const float sideTitleHeight = 40;
        const float sideGap = 36;
        (List<MediaItem> Items, bool IsArtist)[] allLists =
        [
            (_foundArtists, true),
            (_foundPlaylists, false),
        ];
        var sideLists = allLists.Where(list => list.Items.Count > 0).ToArray();
        // Artists and playlists get a column each when there is room. Otherwise they share one.
        bool hasColumns = _contentWidth >= 1000 && sideLists.Length == 2;
        int sideShown = hasColumns || sideLists.Length == 1 ? sideItems : sideItems / 2;
        float GetSideHeight(List<MediaItem> list) =>
            sideTitleHeight + Math.Min(sideShown, list.Count) * tileHeight + 28;
        float sideHeight =
            !hasSide ? 0
            : hasColumns ? sideLists.Max(list => GetSideHeight(list.Items))
            : sideLists.Sum(list => GetSideHeight(list.Items));
        bool offersRecent =
            _submittedQuery == "" && !isWaiting && _searchText == "" && RecentSearches.Count > 0;
        if (offersRecent)
            listHeight = SectionTitleHeight + RecentSearches.Count * RecentSearchHeight;
        float contentHeight = SearchHeaderHeight + Math.Max(listHeight, sideHeight) + 44;
        float y = BeginScroll(contentHeight, SearchHeaderHeight - 12) + SearchHeaderHeight;
        if (offersRecent)
            DrawRecentSearches(y);
        else if (hasResults && isLists)
            for (int i = 0; i < matches.Count; i++)
                DrawSearchTile(
                    matches[i],
                    showsArtists,
                    _contentLeft,
                    y + i * tileHeight,
                    _contentWidth,
                    tileHeight
                );
        else if (hasResults)
        {
            float sideWidth = Math.Clamp(_contentWidth * (hasColumns ? .23f : .32f), 220, 340);
            int columns =
                !hasSide ? 0
                : hasColumns ? 2
                : 1;
            DrawTrackTable(
                _tracks,
                _contentLeft,
                y,
                _contentWidth - columns * (sideWidth + sideGap),
                index => RunAndReport(() => PlayFromListAsync(_tracks[index], _tracks, index)),
                true
            );
            float sideX = _contentRight - columns * sideWidth - (columns - 1) * sideGap;
            float sideY = y - 8;
            foreach (var (items, isArtist) in hasSide ? sideLists : [])
            {
                _widgets.DrawTab(
                    isArtist ? Translate("Artists") : "Playlists",
                    sideX,
                    sideY,
                    false,
                    () => SetSearchFilter(isArtist ? SearchFilter.Artists : SearchFilter.Playlists),
                    17
                );
                for (int i = 0; i < Math.Min(sideShown, items.Count); i++)
                    DrawSearchTile(
                        items[i],
                        isArtist,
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
            DrawSkeletonRows(y, 7);
        else if (isEmpty && !DrawLimitNotice("search", y))
            DrawHintText(Translate("No results with that name."), y);
        EndScroll();
        // Stays in place while the results move under it.
        DrawFilterBar(TopBarHeight + 6);
        if (offersRecent)
            return;
        if (_submittedQuery == "" && !isWaiting)
            DrawEmptyState(
                Translate("What do you want to hear?"),
                _spotify.Connected || _isTestMode
                    ? Translate("Type to search songs, artists and playlists.")
                    : Translate("Connect your account to search."),
                Translate("Connect Spotify"),
                _spotify.Connected || _isTestMode ? null : OpenWelcome,
                SearchHeaderHeight + TopBarHeight
            );
    }
}
