namespace Aura;

/// <summary>
/// The first page: a mix for now, shortcuts, new releases and the lists of Spotify.
/// </summary>
internal sealed partial class HomeScreen(MainWindow window) : AppScreen(window)
{
    internal const float SectionGap = 44;
    internal const float SectionTitleHeight = 40;
    private const float ShortcutHeight = 62;
    private const float ReleaseRowHeight = 76;
    private const float RecentLabelHeight = 50;
    private bool IsOnline => Spotify.Connected || IsTestMode && Library.Playlists.Items.Count > 0;

    internal void Draw()
    {
        if (!IsOnline)
        {
            DrawWelcomeHome();
            return;
        }
        Arrange();
        float heroHeight = Math.Clamp((PlayerTop - MainWindow.TopBarHeight) * .42f, 210, 290);
        int shortcutColumns = ContentWidth > 1240 ? 4 : 3;
        var shortcuts = Shortcuts.Take(shortcutColumns * 2).ToList();
        int shortcutRows = (shortcuts.Count + shortcutColumns - 1) / shortcutColumns;
        float coversHeight = GetRecentHeight();
        float suggestionsHeight = ShownSuggestions.Count == 0 ? 0 : FeaturedHeight;
        var releases = ShownReleases;
        float releasesHeight =
            releases.Count == 0
                ? 0
                : SectionTitleHeight + releases.Count * ReleaseRowHeight + SectionGap;
        float y = Window.BeginScroll(
            16
                + heroHeight
                + SectionGap
                + SectionTitleHeight
                + shortcutRows * ShortcutHeight
                + SectionGap
                + FeaturedHeight
                + coversHeight
                + suggestionsHeight
                + releasesHeight
                + GetCountriesHeight(shortcutColumns)
        );
        y += 16;
        if (Window.IsInViewport(y, heroHeight))
            DrawDailyMix(y, heroHeight);
        y += heroHeight + SectionGap;
        DrawSectionTitle(Translate("Your playlists"), y);
        y += SectionTitleHeight;
        DrawShortcuts(shortcuts, shortcutColumns, y);
        y += shortcutRows * ShortcutHeight + SectionGap;
        if (Window.IsInViewport(y, FeaturedHeight))
            DrawFeatured(y);
        y += FeaturedHeight;
        if (coversHeight > 0)
            DrawRecent(y);
        y += coversHeight;
        if (suggestionsHeight > 0 && Window.IsInViewport(y, suggestionsHeight))
            DrawSuggestions(y);
        y += suggestionsHeight;
        if (releasesHeight > 0)
            DrawNewReleases(releases, y);
        y += releasesHeight;
        DrawCountries(y, shortcutColumns);
        Window.EndScroll();
    }

    internal void DrawSectionTitle(string title, float y) =>
        Canvas.DrawLabel(title, ContentLeft, y, ContentWidth, 28, 21, InkColor, 1);

    private void DrawWelcomeHome() =>
        Window.DrawEmptyState(
            Translate("Your music, no noise"),
            Translate("Connect your Spotify Premium account to start."),
            Translate("Connect Spotify"),
            Window.GuideScreen.OpenWelcome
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
        float coverX = ContentRight - height;
        float width = coverX - ContentLeft - 32;
        float bottom = y + height;
        var opener = Dj.GetNextOpener();
        DrawCover(
            opener?.Cover ?? Player.CurrentTrack?.Cover,
            coverX,
            y,
            height,
            Icons.HeartFilled
        );
        string title = GetMomentName(DateTime.Now);
        float titleSize = 62;
        while (titleSize > 34 && Canvas.MeasureText(title, titleSize, 2) > width)
            titleSize -= 2;
        Canvas.DrawLabel(
            title,
            ContentLeft - titleSize * .04f,
            bottom - 106 - titleSize * 1.2f,
            width + 8,
            titleSize * 1.2f,
            titleSize,
            InkColor,
            2
        );
        Canvas.DrawLabel(
            Dj.IsBuilding
                ? Dj.PoolSize == 0
                    ? Translate("Reading your library…")
                    : string.Format(
                        CurrentCulture,
                        Translate("Choosing from {0} songs…"),
                        Dj.PoolSize
                    )
                : opener == null
                    ? Translate("A mix of what you like and something new.")
                    : string.Format(
                        Translate("A mix for right now. It starts with {0} by {1}."),
                        opener.Title,
                        opener.PrimaryArtist
                    ),
            ContentLeft,
            bottom - 98,
            width,
            26,
            16,
            MutedColor
        );
        bool isPlayingHere = Player.Source?.IsDj == true && Player.IsPlaying;
        Widgets.DrawButton(
            isPlayingHere ? Translate("Pause") : Translate("Play"),
            ContentLeft,
            bottom - 42,
            136,
            () =>
                RunAndReport(
                    isPlayingHere
                        ? Player.TogglePlaybackAsync
                        : () => Dj.StartAsync(likedOnly: false)
                ),
            height: 42,
            showsPlay: !isPlayingHere
        );
        float x = ContentLeft + 162;
        foreach (var (level, name) in Dj.Levels)
            x = Widgets.DrawTab(
                name,
                x,
                bottom - 38,
                Dj.Taste.Level == level,
                () => Window.DjPanel.SetLevel(level),
                14,
                22
            );
        if (Player.IsSuspended && Player.CurrentTrack != null && width > 560)
            Widgets.DrawButton(
                Translate("Resume"),
                x + 6,
                bottom - 42,
                104,
                () => RunAndReport(Player.TogglePlaybackAsync),
                false,
                42
            );
    }

    private void DrawShortcuts(List<MediaItem> items, int columns, float y)
    {
        const float gap = 28;
        float width = (ContentWidth - gap * (columns - 1)) / columns;
        for (int i = 0; i < items.Count; i++)
        {
            MediaItem item = items[i];
            bool isLiked = MainWindow.IsLikedShortcut(item);
            float x = ContentLeft + i % columns * (width + gap);
            float top = y + i / columns * ShortcutHeight;
            if (!Window.IsInViewport(top, ShortcutHeight))
                continue;
            bool isHovered = Widgets.AddHitArea(x, top, width, ShortcutHeight, () =>
                Navigate(isLiked ? Page.Liked : Page.Playlist, isLiked ? null : item)
            );
            Window.OfferMenu(item, Page.Playlist);
            float hover = Widgets.GetHoverAmount(isHovered);
            Window.DrawRowHighlight(x, top, width, ShortcutHeight, .09f * hover);
            DrawCover(item.Cover, x, top + 9, 44, isLiked ? Icons.HeartFilled : Icons.Library);
            bool isChanged = Library.Versions.IsChanged(item);
            if (isChanged)
                Window.CollectionScreen.DrawChangedDot(x + width - 14, top + 21, isHovered);
            float nameWidth = width - (isChanged ? 80 : 58);
            Canvas.DrawLabel(item.Name, x + 58, top + 10, nameWidth, 22, 15, InkColor, 1);
            Canvas.DrawLabel(
                item.Count > 0 ? MainWindow.FormatTrackCount(item.Count) : item.Info,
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
            return ((ContentWidth - RecentLabelHeight - 3 * gap) / 4, gap);
        }
    }

    /// <summary>One large cover beside four small ones.</summary>
    private float GetRecentHeight()
    {
        if (ShownRecent.Count == 0)
            return 0;
        var (small, gap) = RecentCell;
        return SectionTitleHeight + 2 * (small + RecentLabelHeight) + gap + SectionGap;
    }

    private void DrawRecent(float y)
    {
        DrawSectionTitle(
            HasRecentHistory ? Translate("Listen again") : Translate("Your top albums this month"),
            y
        );
        y += SectionTitleHeight;
        var (small, gap) = RecentCell;
        float large = 2 * small + gap + RecentLabelHeight;
        DrawRecentCover(ShownRecent[0], ContentLeft, y, large);
        for (int i = 1; i < 5; i++)
        {
            int cell = i - 1;
            DrawRecentCover(
                ShownRecent[i],
                ContentLeft + large + gap + cell % 2 * (small + gap),
                y + cell / 2 * (small + RecentLabelHeight + gap),
                small
            );
        }
    }

    private void DrawRecentCover(MediaItem item, float x, float y, float size)
    {
        if (!Window.IsInViewport(y, size + RecentLabelHeight))
            return;
        bool isPlaylist =
            SpotifyLists.IsOwnedBySpotify(item.Id)
            || Library.Playlists.Items.Any(playlist => playlist.Id == item.Id);
        bool isHovered = Widgets.AddHitArea(x, y, size, size + RecentLabelHeight - 4, () =>
            Navigate(isPlaylist ? Page.Playlist : Page.Album, item)
        );
        Window.OfferMenu(item, isPlaylist ? Page.Playlist : Page.Album);
        DrawCover(item.Cover, x, y, size);
        Window.DrawCoverHighlight(x, y, size, isHovered);
        Canvas.DrawLabel(item.Name, x, y + size + 7, size, 21, 15, InkColor, 1);
        Canvas.DrawLabel(
            item.Info == "" ? "Playlist" : item.Info,
            x,
            y + size + 28,
            size,
            19,
            13,
            MutedColor
        );
    }

    private void DrawNewReleases(List<ReleaseReader.Release> releases, float y)
    {
        DrawSectionTitle(Translate("New from your artists"), y);
        string all = Translate("See all");
        Window.GuideScreen.DrawTextLink(
            all,
            ContentRight - Canvas.MeasureText(all, 13, 1),
            y + 3,
            () => Navigate(Page.Releases)
        );
        y += SectionTitleHeight;
        foreach (var release in releases)
        {
            if (Window.IsInViewport(y, ReleaseRowHeight))
            {
                bool isHovered = Widgets.AddHitArea(
                    ContentLeft,
                    y,
                    ContentWidth,
                    ReleaseRowHeight,
                    () => Navigate(Page.Album, release.Album)
                );
                Window.OfferMenu(release.Album, Page.Album);
                float hover = Widgets.GetHoverAmount(isHovered);
                Window.DrawRowHighlight(
                    ContentLeft,
                    y,
                    ContentWidth,
                    ReleaseRowHeight,
                    .09f * hover
                );
                DrawCover(release.Album.Cover, ContentLeft, y + 10, 56);
                float width = ContentWidth - 230;
                Canvas.DrawLabel(
                    release.Album.Name,
                    ContentLeft + 74 + 4 * hover,
                    y + 12,
                    width,
                    30,
                    22,
                    InkColor,
                    1
                );
                Canvas.DrawLabel(
                    release.Album.Info,
                    ContentLeft + 74 + 4 * hover,
                    y + 43,
                    width,
                    20,
                    13,
                    MutedColor
                );
                Canvas.DrawLabel(
                    DescribeReleaseDate(release.Date, DateTime.Today),
                    ContentRight - 150,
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
