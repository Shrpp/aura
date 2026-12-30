namespace Aura;

internal sealed partial class MainWindow
{
    private int _trackTotal;
    private int _likedTotal;
    private bool _isFilteringList;

    private bool CanFilterList => _page is Page.Playlist or Page.Liked or Page.Album;

    private void ToggleListFilter()
    {
        _isFilteringList = !_isFilteringList;
        _listView = _listView with { Text = "" };
        _scroll = 0;
        _inputBox.Text = "";
        _inputBox.PlaceholderText = Translate("Title, artist or album");
        LayoutInputs();
        if (_isFilteringList)
        {
            _inputBox.Focus();
            RunAndReport(LoadWholeListAsync);
        }
        else
            ActiveControl = null;
        Invalidate();
    }

    private float ListCoverSize => Math.Clamp((_playerTop - TopBarHeight) * .4f, 190, 270);

    private float ListHeaderHeight =>
        ListCoverSize + (HasListTools ? 38 + FilterRowHeight + ColumnHeaderHeight : 56);

    private void DrawTrackListPage()
    {
        if (!_spotify.Connected && !_isTestMode)
        {
            DrawSignInPrompt();
            return;
        }
        if (_isPlaylistBlocked && !IsSpotifyList && _tracks.Count == 0)
        {
            DrawBlockedPlaylist();
            return;
        }
        float coverSize = ListCoverSize;
        float headerHeight = ListHeaderHeight;
        var shown = ShownTracks;
        float y = BeginScroll(headerHeight + shown.Count * ScrollStep + 44);
        if (IsInViewport(y, headerHeight))
            DrawListHeader(y + 18, coverSize);
        float rowsY = y + headerHeight;
        if (HasListTools)
        {
            float filtersY = rowsY - ColumnHeaderHeight - FilterRowHeight;
            if (IsInViewport(filtersY, FilterRowHeight))
                DrawFilterRow(filtersY);
            // The names of the columns stop under the top bar, and the songs pass below them.
            float columnsY = Math.Max(TopBarHeight, rowsY - ColumnHeaderHeight);
            if (_selectedIds.Count == 0)
                DrawColumnHeader(columnsY);
            else
                DrawSelectionBar(columnsY);
            LimitViewport(columnsY + ColumnHeaderHeight);
        }
        else if (_selectedIds.Count > 0)
        {
            float barY = Math.Max(TopBarHeight, rowsY - ColumnHeaderHeight);
            DrawSelectionBar(barY);
            LimitViewport(barY + ColumnHeaderHeight);
        }
        _listRowsTop = rowsY;
        DrawTrackTable(
            shown,
            _contentLeft,
            rowsY,
            _contentWidth,
            index => ClickShownTrack(index, ModifierKeys),
            showsCovers: _page != Page.Album,
            showsNumbers: _page != Page.Album
        );
        if (_tracks.Count == 0 && (_isLoadingTracks || _hasMoreTracks))
            DrawSkeletonRows(rowsY, 8);
        else if (_tracks.Count == 0 && DrawLimitNotice(PageRequestKinds[0], rowsY + 8)) { }
        else if (shown.Count == 0)
            _canvas.DrawLabel(
                _listView != DefaultListView ? Translate("Nothing matches your search.")
                    : IsSpotifyList
                        ? Translate("Spotify shows this playlist's songs once it starts playing.")
                    : Translate("This list has no songs available."),
                _contentLeft,
                rowsY + 8,
                _contentWidth,
                40,
                15,
                MutedColor
            );
        EndScroll();
        if (_isFilteringList)
            DrawField(_inputBox, _windowWidth - 466, 12, 250, 36);
    }

    /// <summary>
    /// A filtered or ordered list plays as it is shown. Typing only finds a song, so the original
    /// list goes on after it.
    /// </summary>
    private void PlayShownTrack(Song track) =>
        RunAndReport(() =>
        {
            if (!_listView.IsRefined)
                return PlayFromListAsync(track, _tracks, _tracks.IndexOf(track));
            var shown = ShownTracks.ToList();
            return PlaySourceAsync(new(GetPageCaption(), null, shown), shown.IndexOf(track));
        });

    private bool IsPlayingThisList =>
        _playbackSource != null
        && (
            _page == Page.Liked
                ? _playbackSource.Name == GetPageCaption()
                : _playbackSource.ContextUri?.EndsWith(":" + _currentItem?.Id) == true
        );

    private void DrawListHeader(float y, float coverSize)
    {
        bool isLiked = _page == Page.Liked;
        DrawCover(
            isLiked ? "" : _currentItem.Cover,
            _contentLeft,
            y,
            coverSize,
            isLiked ? Icons.HeartFilled : Icons.Library
        );
        float x = _contentLeft + coverSize + 32;
        float width = _contentRight - x;
        string title = GetPageCaption();
        float titleSize = 60;
        while (titleSize > 30 && _canvas.MeasureText(title, titleSize, 2) > width)
            titleSize -= 3;
        float bottom = y + coverSize;
        _canvas.DrawLabel(
            title,
            x - titleSize * .04f,
            bottom - 88 - titleSize * 1.2f,
            width,
            titleSize * 1.2f,
            titleSize,
            InkColor,
            2
        );
        _canvas.DrawLabel(DescribeList(), x, bottom - 82, width, 24, 15, MutedColor);
        bool isPlayingHere = IsPlayingThisList && _isPlaying;
        _widgets.DrawButton(
            isPlayingHere ? Translate("Pause") : Translate("Play"),
            x,
            bottom - 40,
            136,
            () =>
            {
                if (IsPlayingThisList)
                    RunAndReport(TogglePlaybackAsync);
                else if (IsSpotifyList)
                    RunAndReport(() => PlayWholeListAsync(_currentItem, _page));
                else if (ShownTracks.Count > 0)
                    PlayShownTrack(ShownTracks[0]);
            },
            showsPlay: !isPlayingHere
        );
        if (_tracks.Count == 0 && IsSpotifyList)
            return;
        _widgets.DrawIconButton(
            Icons.Shuffle,
            x + 168,
            bottom - 20,
            () => RunAndReport(ShuffleQueueAsync),
            18
        );
        _widgets.DrawIconButton(
            Icons.Search,
            x + 212,
            bottom - 20,
            ToggleListFilter,
            16,
            _isFilteringList
        );
        if (_page == Page.Album)
            _widgets.DrawIconButton(
                IsPageItemSaved ? Icons.HeartFilled : Icons.Heart,
                x + 256,
                bottom - 20,
                () => RunAndReport(TogglePageItemAsync),
                17
            );
        if (_currentTrack != null)
            _widgets.DrawIconButton(
                Icons.Locate,
                x + (_page == Page.Album ? 300 : 256),
                bottom - 20,
                () => RunAndReport(GoToCurrentTrackAsync),
                17
            );
    }

    private string DescribeList()
    {
        int total = Math.Max(_trackTotal, _tracks.Count);
        string text = total == 0 ? "" : FormatTrackCount(total);
        if (!_hasMoreTracks && _tracks.Count > 0)
            text += ", " + FormatLongDuration(_tracks.Sum(track => (long)track.Duration));
        if (IsSpotifyList && _tracks.Count > 0 && _tracksReadOn != default)
            text += "   ·   " + DescribeReadOn(_tracksReadOn, DateTime.Today);
        string author = _currentItem?.Info ?? "";
        return _page == Page.Liked || author == "" ? text
            : text == "" ? author
            : author + "   ·   " + text;
    }

    internal static string FormatLongDuration(long milliseconds)
    {
        long minutes = (milliseconds + 30000) / 60000;
        return minutes < 60 ? $"{minutes} min" : $"{minutes / 60} h {minutes % 60} min";
    }

    private void DrawBlockedPlaylist() =>
        DrawEmptyState(
            _currentItem.Name,
            Translate("Spotify doesn't share this playlist's songs with other apps."),
            Translate("Open in Spotify"),
            () => OpenUrl("https://open.spotify.com/playlist/" + _currentItem.Id)
        );

    private void DrawQueuePage()
    {
        const float headerHeight = 88;
        float y = BeginScroll(headerHeight + _upcoming.Count * ScrollStep + 44);
        _canvas.DrawLabel(Translate("Queue"), _contentLeft, y + 12, 500, 52, 38, InkColor, 2);
        DrawTrackTable(
            _upcoming,
            _contentLeft,
            y + headerHeight,
            _contentWidth,
            index => RunAndReport(() => PlayFromListAsync(_upcoming[index], _upcoming, index)),
            true
        );
        EndScroll();
        if (_upcoming.Count == 0)
            DrawEmptyState(
                Translate("Your queue is empty"),
                Translate("Choose a song and the music continues."),
                Translate("View my collection"),
                () => Navigate(_spotify.Connected ? Page.Playlists : Page.Settings)
            );
    }
}
