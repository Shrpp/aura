namespace Aura;

internal sealed partial class MainWindow
{
    private const float SectionGap = 44;
    private const float SectionTitleHeight = 40;
    private const float ShortcutHeight = 62;
    private const float ReleaseRowHeight = 76;
    private const float RecentLabelHeight = 50;

    private bool IsOnline =>
        _spotify.Connected || _isTestMode && _library.Playlists.Items.Count > 0;

    private void DrawHomePage()
    {
        if (!IsOnline)
        {
            DrawWelcomeHome();
            return;
        }
        float heroHeight = Math.Clamp((_playerTop - TopBarHeight) * .42f, 210, 290);
        int shortcutColumns = _contentWidth > 1240 ? 4 : 3;
        var shortcuts = GetShortcuts(shortcutColumns * 2);
        int shortcutRows = (shortcuts.Count + shortcutColumns - 1) / shortcutColumns;
        float coversHeight = GetRecentHeight();
        float releasesHeight =
            _newReleases.Count == 0
                ? 0
                : SectionTitleHeight + _newReleases.Count * ReleaseRowHeight + SectionGap;
        float y = BeginScroll(
            16
                + heroHeight
                + SectionGap
                + SectionTitleHeight
                + shortcutRows * ShortcutHeight
                + SectionGap
                + FeaturedHeight
                + coversHeight
                + releasesHeight
                + GetCountriesHeight(shortcutColumns)
        );
        y += 16;
        if (IsInViewport(y, heroHeight))
            DrawDailyMix(y, heroHeight);
        y += heroHeight + SectionGap;
        DrawSectionTitle(Translate("Your playlists"), y);
        y += SectionTitleHeight;
        DrawShortcuts(shortcuts, shortcutColumns, y);
        y += shortcutRows * ShortcutHeight + SectionGap;
        if (IsInViewport(y, FeaturedHeight))
            DrawFeatured(y);
        y += FeaturedHeight;
        if (coversHeight > 0)
            DrawRecent(y);
        y += coversHeight;
        if (releasesHeight > 0)
            DrawNewReleases(y);
        y += releasesHeight;
        DrawCountries(y, shortcutColumns);
        EndScroll();
    }

    private void DrawSectionTitle(string title, float y) =>
        _canvas.DrawLabel(title, _contentLeft, y, _contentWidth, 28, 21, InkColor, 1);

    private void DrawWelcomeHome() =>
        DrawEmptyState(
            Translate("Your music, no noise"),
            Translate("Connect your Spotify Premium account to start."),
            Translate("Connect Spotify"),
            OpenWelcome
        );

    /// <summary>The mix is named after the moment, such as "Wednesday night".</summary>
    internal static string GetMomentName(DateTime now)
    {
        // Before dawn still feels like the night before.
        var day = now.Hour < 5 ? now.AddDays(-1) : now;
        string name = CurrentCulture.DateTimeFormat.GetDayName(day.DayOfWeek);
        name = char.ToUpper(name[0], CurrentCulture) + name[1..];
        string part = now.Hour switch
        {
            < 5 or >= 20 => Translate("night"),
            < 12 => Translate("morning"),
            _ => Translate("afternoon"),
        };
        return name + " " + part;
    }

    private void DrawDailyMix(float y, float height)
    {
        float coverX = _contentRight - height;
        float width = coverX - _contentLeft - 32;
        float bottom = y + height;
        var opener = GetNextOpener();
        DrawCover(opener?.Cover ?? _currentTrack?.Cover, coverX, y, height, Icons.HeartFilled);
        string title = GetMomentName(DateTime.Now);
        float titleSize = 62;
        while (titleSize > 34 && _canvas.MeasureText(title, titleSize, 2) > width)
            titleSize -= 2;
        _canvas.DrawLabel(
            title,
            _contentLeft - titleSize * .04f,
            bottom - 106 - titleSize * 1.2f,
            width + 8,
            titleSize * 1.2f,
            titleSize,
            InkColor,
            2
        );
        _canvas.DrawLabel(
            _isBuildingDj
                ? _djPoolSize == 0
                    ? Translate("Reading your library…")
                    : string.Format(
                        CurrentCulture,
                        Translate("Choosing from {0} songs…"),
                        _djPoolSize
                    )
                : opener == null
                    ? Translate("A mix of what you like and something new.")
                    : string.Format(
                        Translate("A mix for right now. It starts with {0} by {1}."),
                        opener.Title,
                        opener.PrimaryArtist
                    ),
            _contentLeft,
            bottom - 98,
            width,
            26,
            16,
            MutedColor
        );
        bool isPlayingHere = _playbackSource?.Name == DjSourceName && _isPlaying;
        _widgets.DrawButton(
            isPlayingHere ? Translate("Pause") : Translate("Play"),
            _contentLeft,
            bottom - 42,
            136,
            () =>
                RunAndReport(
                    isPlayingHere ? TogglePlaybackAsync : () => StartDjAsync(likedOnly: false)
                ),
            height: 42,
            showsPlay: !isPlayingHere
        );
        float x = _contentLeft + 162;
        foreach (var (level, name) in DjLevels)
            x = _widgets.DrawTab(
                name,
                x,
                bottom - 38,
                Taste.Level == level,
                () => SetDjLevel(level),
                14,
                22
            );
        if (_isSuspended && _currentTrack != null && width > 560)
            _widgets.DrawButton(
                Translate("Resume"),
                x + 6,
                bottom - 42,
                104,
                () => RunAndReport(TogglePlaybackAsync),
                false,
                42
            );
    }

    /// <summary>Liked first, then the playlists played lately, then the rest.</summary>
    private List<MediaItem> GetShortcuts(int count)
    {
        var recent = _recentItems.Where(item => _library.Playlists.Items.Any(p => p.Id == item.Id));
        return
        [
            LikedShortcut,
            .. recent.Concat(_library.Playlists.Items).DistinctBy(item => item.Id).Take(count - 1),
        ];
    }

    private void DrawShortcuts(List<MediaItem> items, int columns, float y)
    {
        const float gap = 28;
        float width = (_contentWidth - gap * (columns - 1)) / columns;
        for (int i = 0; i < items.Count; i++)
        {
            MediaItem item = items[i];
            bool isLiked = IsLikedShortcut(item);
            float x = _contentLeft + i % columns * (width + gap);
            float top = y + i / columns * ShortcutHeight;
            if (!IsInViewport(top, ShortcutHeight))
                continue;
            bool isHovered = _widgets.AddHitArea(x, top, width, ShortcutHeight, () =>
                Navigate(isLiked ? Page.Liked : Page.Playlist, isLiked ? null : item)
            );
            OfferMenu(item, Page.Playlist);
            float hover = _widgets.GetHoverAmount(isHovered);
            DrawRowHighlight(x, top, width, ShortcutHeight, .09f * hover);
            DrawCover(item.Cover, x, top + 9, 44, isLiked ? Icons.HeartFilled : Icons.Library);
            _canvas.DrawLabel(item.Name, x + 58, top + 10, width - 58, 22, 15, InkColor, 1);
            _canvas.DrawLabel(
                item.Count > 0 ? FormatTrackCount(item.Count) : item.Info,
                x + 58,
                top + 32,
                width - 58,
                19,
                13,
                MutedColor
            );
        }
    }

    private (float Small, float Gap) RecentCell
    {
        get
        {
            const float gap = 18;
            return ((_contentWidth - RecentLabelHeight - 3 * gap) / 4, gap);
        }
    }

    /// <summary>One large cover beside four small ones.</summary>
    private float GetRecentHeight()
    {
        if (_recentItems.Count < 5)
            return 0;
        var (small, gap) = RecentCell;
        return SectionTitleHeight + 2 * (small + RecentLabelHeight) + gap + SectionGap;
    }

    private void DrawRecent(float y)
    {
        DrawSectionTitle(
            _hasRecentHistory ? Translate("Listen again") : Translate("Your top albums this month"),
            y
        );
        y += SectionTitleHeight;
        var (small, gap) = RecentCell;
        float large = 2 * small + gap + RecentLabelHeight;
        DrawRecentCover(_recentItems[0], _contentLeft, y, large);
        for (int i = 1; i < 5; i++)
        {
            int cell = i - 1;
            DrawRecentCover(
                _recentItems[i],
                _contentLeft + large + gap + cell % 2 * (small + gap),
                y + cell / 2 * (small + RecentLabelHeight + gap),
                small
            );
        }
    }

    private void DrawRecentCover(MediaItem item, float x, float y, float size)
    {
        if (!IsInViewport(y, size + RecentLabelHeight))
            return;
        bool isPlaylist =
            SpotifyLists.IsOwnedBySpotify(item.Id)
            || _library.Playlists.Items.Any(playlist => playlist.Id == item.Id);
        bool isHovered = _widgets.AddHitArea(x, y, size, size + RecentLabelHeight - 4, () =>
            Navigate(isPlaylist ? Page.Playlist : Page.Album, item)
        );
        OfferMenu(item, isPlaylist ? Page.Playlist : Page.Album);
        DrawCover(item.Cover, x, y, size);
        DrawCoverHighlight(x, y, size, isHovered);
        _canvas.DrawLabel(item.Name, x, y + size + 7, size, 21, 15, InkColor, 1);
        _canvas.DrawLabel(
            item.Info == "" ? "Playlist" : item.Info,
            x,
            y + size + 28,
            size,
            19,
            13,
            MutedColor
        );
    }

    private void DrawNewReleases(float y)
    {
        DrawSectionTitle(Translate("New from your artists"), y);
        y += SectionTitleHeight;
        foreach (var release in _newReleases)
        {
            if (IsInViewport(y, ReleaseRowHeight))
            {
                bool isHovered = _widgets.AddHitArea(
                    _contentLeft,
                    y,
                    _contentWidth,
                    ReleaseRowHeight,
                    () => Navigate(Page.Album, release.Album)
                );
                OfferMenu(release.Album, Page.Album);
                float hover = _widgets.GetHoverAmount(isHovered);
                DrawRowHighlight(_contentLeft, y, _contentWidth, ReleaseRowHeight, .09f * hover);
                DrawCover(release.Album.Cover, _contentLeft, y + 10, 56);
                float width = _contentWidth - 230;
                _canvas.DrawLabel(
                    release.Album.Name,
                    _contentLeft + 74 + 4 * hover,
                    y + 12,
                    width,
                    30,
                    22,
                    InkColor,
                    1
                );
                _canvas.DrawLabel(
                    release.Album.Info,
                    _contentLeft + 74 + 4 * hover,
                    y + 43,
                    width,
                    20,
                    13,
                    MutedColor
                );
                _canvas.DrawLabel(
                    DescribeReleaseDate(release.Date, DateTime.Today),
                    _contentRight - 150,
                    y,
                    150,
                    ReleaseRowHeight,
                    14,
                    MutedColor,
                    0,
                    2
                );
            }
            y += ReleaseRowHeight;
        }
    }

    internal static string DescribeReleaseDate(DateTime date, DateTime today)
    {
        int days = (today - date).Days;
        return days <= 0 ? Translate("Today")
            : days == 1 ? Translate("Yesterday")
            : days < 14 ? string.Format(Translate("{0} days ago"), days)
            : date.ToString("d MMM", CurrentCulture);
    }
}
