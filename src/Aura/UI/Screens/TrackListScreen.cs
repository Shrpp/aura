namespace Aura;

/// <summary>A list of songs: a playlist, an album or Liked Songs.</summary>
internal sealed partial class TrackListScreen(MainWindow window) : AppScreen(window)
{
    internal int TrackTotal { get; set; }
    internal bool IsFilteringList { get; set; }
    internal bool CanFilterList => Window.Page is Page.Playlist or Page.Liked or Page.Album;

    internal void ToggleListFilter()
    {
        IsFilteringList = !IsFilteringList;
        ListView = ListView with { Text = "" };
        Window.ScrollTarget = 0;
        Window.InputBox.Text = "";
        Window.InputBox.PlaceholderText = Translate("Title, artist or album");
        Window.LayoutInputs();
        if (IsFilteringList)
        {
            Window.InputBox.Focus();
            RunAndReport(LoadWholeListAsync);
        }
        else
            Window.ActiveControl = null;
        Invalidate();
    }

    private float ListCoverSize =>
        Math.Clamp((PlayerTop - MainWindow.TopBarHeight) * .4f, 190, 270);

    private float ListHeaderHeight =>
        ListCoverSize + (HasListTools ? 38 + FilterRowHeight + ColumnHeaderHeight : 56);

    internal void Draw()
    {
        if (!Spotify.Connected && !IsTestMode)
        {
            Window.DrawSignInPrompt();
            return;
        }
        if (IsBlocked && !IsSpotifyList && Window.Tracks.Count == 0)
        {
            DrawBlockedPlaylist();
            return;
        }
        float coverSize = ListCoverSize;
        float headerHeight = ListHeaderHeight;
        var shown = ShownTracks;
        float y = Window.BeginScroll(headerHeight + shown.Count * MainWindow.ScrollStep + 44);
        if (Window.IsInViewport(y, headerHeight))
            DrawListHeader(y + 18, coverSize);
        float rowsY = y + headerHeight;
        if (HasListTools)
        {
            float filtersY = rowsY - ColumnHeaderHeight - FilterRowHeight;
            if (Window.IsInViewport(filtersY, FilterRowHeight))
                DrawFilterRow(filtersY);
            // The names of the columns stop under the top bar, and the songs pass below them.
            float columnsY = Math.Max(MainWindow.TopBarHeight, rowsY - ColumnHeaderHeight);
            if (SelectedIds.Count == 0)
                DrawColumnHeader(columnsY);
            else
                DrawSelectionBar(columnsY);
            Window.LimitViewport(columnsY + ColumnHeaderHeight);
        }
        else if (SelectedIds.Count > 0)
        {
            float barY = Math.Max(MainWindow.TopBarHeight, rowsY - ColumnHeaderHeight);
            DrawSelectionBar(barY);
            Window.LimitViewport(barY + ColumnHeaderHeight);
        }
        ListRowsTop = rowsY;
        DrawTrackTable(
            shown,
            ContentLeft,
            rowsY,
            ContentWidth,
            index => ClickShownTrack(index, Control.ModifierKeys),
            showsCovers: Window.Page != Page.Album,
            showsNumbers: Window.Page != Page.Album
        );
        if (Window.Tracks.Count == 0 && (Window.IsLoadingTracks || Window.HasMoreTracks))
            Window.DrawSkeletonRows(rowsY, 8);
        else if (
            Window.Tracks.Count == 0
            && Window.DrawLimitNotice(Window.PageRequestKinds[0], rowsY + 8)
        ) { }
        else if (shown.Count == 0)
            Canvas.DrawLabel(
                ListView != DefaultListView ? Translate("Nothing matches your search.")
                    : IsSpotifyList
                        ? Translate("Spotify shows this playlist's songs once it starts playing.")
                    : Translate("This list has no songs available."),
                ContentLeft,
                rowsY + 8,
                ContentWidth,
                40,
                15,
                MutedColor
            );
        Window.EndScroll();
        if (IsFilteringList)
            Window.DrawField(Window.InputBox, Window.WindowWidth - 466, 12, 250, 36);
    }

    /// <summary>
    /// A filtered or ordered list plays as it is shown. Typing only finds a song, so the original
    /// list goes on after it.
    /// </summary>
    private void PlayShownTrack(Song track) =>
        RunAndReport(() =>
        {
            if (!ListView.IsRefined)
                return PlayFromListAsync(track, Window.Tracks, Window.Tracks.IndexOf(track));
            var shown = ShownTracks.ToList();
            return Player.PlaySourceAsync(
                new(Window.TopBar.GetPageCaption(), null, shown),
                shown.IndexOf(track)
            );
        });

    internal bool IsPlayingThisList =>
        Player.Source != null
        && (
            Window.Page == Page.Liked
                ? Player.Source.Name == Window.TopBar.GetPageCaption()
                : Player.Source.ContextUri?.EndsWith(":" + Window.CurrentItem?.Id) == true
        );

    private void DrawListHeader(float y, float coverSize)
    {
        bool isLiked = Window.Page == Page.Liked;
        var own =
            Window.Page == Page.Playlist
                ? Window.PlaylistDetails.FindOwn(Window.CurrentItem)
                : null;
        void EditDetails() => Window.PlaylistDetails.Open(own);
        if (own != null)
            Window.PlaylistDetails.DrawEditableCover(
                own.Cover,
                ContentLeft,
                y,
                coverSize,
                Translate("Edit details"),
                EditDetails
            );
        else if (isLiked)
            Window.LikedCover.Draw(ContentLeft, y, coverSize);
        else
            DrawCover(Window.CurrentItem.Cover, ContentLeft, y, coverSize, Icons.Library);
        float x = ContentLeft + coverSize + 32;
        float width = ContentRight - x;
        string title = Window.TopBar.GetPageCaption();
        float titleSize = 60;
        while (titleSize > 30 && Canvas.MeasureText(title, titleSize, 2) > width)
            titleSize -= 3;
        float bottom = y + coverSize;
        string description = Window.Page == Page.Playlist ? Window.CurrentItem.Description : "";
        float loading = Widgets.GlideTo("list-loading", IsLoadingWholeList ? 1 : 0);
        float loadingHeight = 26 * loading;
        float descriptionHeight = loadingHeight + (description == "" ? 0 : 26);
        Canvas.DrawLabel(
            title,
            x - titleSize * .04f,
            bottom - 88 - descriptionHeight - titleSize * 1.2f,
            width,
            titleSize * 1.2f,
            titleSize,
            InkColor,
            2
        );
        Canvas.DrawLabel(
            description,
            x,
            bottom - 82 - descriptionHeight,
            Math.Min(width, 760),
            24,
            15,
            InkColor
        );
        float describedY = bottom - 82 - loadingHeight;
        float mixWidth =
            Window.Page == Page.Playlist && Library.Mixed.Contains(Window.CurrentItem)
                ? Window.MixLabel.Draw(x, describedY + 12, 15, showsName: true)
                : 0;
        Canvas.DrawLabel(
            DescribeList(),
            x + mixWidth,
            describedY,
            width - mixWidth,
            24,
            15,
            MutedColor
        );
        if (loading > 0)
            DrawLoadedPart(x, bottom - 70, width, loading);
        bool isPlayingHere = IsPlayingThisList && Player.IsPlaying;
        Widgets.DrawButton(
            isPlayingHere ? Translate("Pause") : Translate("Play"),
            x,
            bottom - 40,
            136,
            () =>
            {
                if (IsPlayingThisList)
                    RunAndReport(Player.TogglePlaybackAsync);
                else if (IsSpotifyList)
                    RunAndReport(() => PlayWholeListAsync(Window.CurrentItem, Window.Page));
                else if (ShownTracks.Count > 0)
                    PlayShownTrack(ShownTracks[0]);
            },
            showsPlay: !isPlayingHere
        );
        bool canSave = Window.CanSaveItem(Window.CurrentItem, Window.Page);
        void DrawSaveButton(float centerX) =>
            Widgets.DrawIconButton(
                Window.IsPageItemSaved ? Icons.HeartFilled : Icons.Heart,
                centerX,
                bottom - 20,
                () => RunAndReport(Window.TogglePageItemAsync),
                17
            );
        if (Window.Tracks.Count == 0 && IsSpotifyList)
        {
            DrawSaveButton(x + 168);
            return;
        }
        Widgets.DrawIconButton(
            Icons.Shuffle,
            x + 168,
            bottom - 20,
            () => RunAndReport(Window.QueuePanel.ShuffleAsync),
            18
        );
        Widgets.DrawIconButton(
            Icons.Search,
            x + 212,
            bottom - 20,
            ToggleListFilter,
            16,
            IsFilteringList
        );
        if (canSave)
            DrawSaveButton(x + 256);
        else if (own != null)
            Widgets.DrawIconButton(Icons.Edit, x + 256, bottom - 20, EditDetails, 17);
        float nextX = x + (canSave || own != null ? 300 : 256);
        if (Player.CurrentTrack != null)
        {
            Widgets.DrawIconButton(
                Icons.Locate,
                nextX,
                bottom - 20,
                () => RunAndReport(GoToCurrentTrackAsync),
                17
            );
            nextX += 44;
        }
        if (!isLiked)
            Widgets.DrawIconButton(
                Icons.More,
                nextX,
                bottom - 20,
                () =>
                    Window.ShowItemMenu(
                        Window.CurrentItem,
                        Window.Page,
                        new(nextX - 16, bottom + 2)
                    ),
                18
            );
    }

    private bool IsLoadingWholeList =>
        Window.HasMoreTracks
        && (NeedsWholeList || Window.Page == Page.Liked && Window.LikedReader.IsRunning);

    /// <summary>A bar with how many songs are here and how many there are.</summary>
    /// <param name="opacity">From 0 to 1, while it comes and goes.</param>
    private void DrawLoadedPart(float x, float middle, float width, float opacity)
    {
        const float barHeight = 6;
        const float textWidth = 300;
        float barWidth = Math.Clamp(width - textWidth, 90, 300);
        // It is full while it goes away.
        float goal = IsLoadingWholeList
            ? Math.Clamp((float)Window.Tracks.Count / Math.Max(1, TrackTotal), 0, 1)
            : 1;
        float part = Widgets.GlideTo("list-loaded", goal);
        if (opacity < 1)
            part = goal;
        float top = middle - barHeight / 2;
        Canvas.FillGlass(x, top, barWidth, barHeight, .14f * opacity, barHeight / 2);
        Canvas.FillShape(
            x,
            top,
            Math.Max(barHeight, barWidth * part),
            barHeight,
            Color.FromArgb((int)(255 * opacity), ToColor(Window.Backdrop.AccentColor)),
            barHeight / 2
        );
        string text =
            $"{Window.Tracks.Count.ToString("N0", CurrentCulture)} / {TrackTotal.ToString("N0", CurrentCulture)}";
        if (Window.Page == Page.Liked && Window.LikedReader.IsWaiting)
            text += "   ·   " + Translate("Waiting for Spotify");
        Canvas.DrawLabel(
            text,
            x + barWidth + 14,
            middle - 12,
            width - barWidth - 14,
            24,
            14,
            BlendRgb(BackgroundColor, InkColor, opacity),
            1
        );
    }

    internal string DescribeList()
    {
        int total = Math.Max(TrackTotal, Window.Tracks.Count);
        string text = total == 0 ? "" : MainWindow.FormatTrackCount(total);
        if (!Window.HasMoreTracks && Window.Tracks.Count > 0)
            text += ", " + FormatLongDuration(Window.Tracks.Sum(track => (long)track.Duration));
        if (IsSpotifyList && Window.Tracks.Count > 0 && _tracksReadOn != default)
            text += "   ·   " + DescribeReadOn(_tracksReadOn, DateTime.Today);
        string author = Window.CurrentItem?.Info ?? "";
        return Window.Page == Page.Liked || author == "" ? text
            : text == "" ? author
            : author + "   ·   " + text;
    }

    internal static string FormatLongDuration(long milliseconds)
    {
        long minutes = (milliseconds + 30000) / 60000;
        return minutes < 60 ? $"{minutes} min" : $"{minutes / 60} h {minutes % 60} min";
    }

    private void DrawBlockedPlaylist() =>
        Window.DrawEmptyState(
            Window.CurrentItem.Name,
            Translate("Spotify doesn't share this playlist's songs with other apps."),
            Translate("Open in Spotify"),
            () => OpenUrl("https://open.spotify.com/playlist/" + Window.CurrentItem.Id)
        );

    internal async Task PlayFromListAsync(Song track, List<Song> source, int index)
    {
        if (source == Player.Upcoming)
        {
            await Player.PlayFromQueueAsync(track, index);
            return;
        }
        Window.SearchScreen.RememberFound(new(Song: track));
        string context = Window.Page is Page.Playlist or Page.Album
            ? "spotify:"
                + (Window.Page == Page.Playlist ? "playlist" : "album")
                + ":"
                + Window.CurrentItem.Id
            : null;
        PlaybackSource playback = new PlaybackSource(
            Window.TopBar.GetPageCaption(),
            context,
            source.ToList(),
            ListPath: Window.Page == Page.Liked ? PlaybackSource.LikedPath : null
        );
        if (
            Settings.ContinuesWithRecommendations
            && Window.Page is Page.Search or Page.Artist
            && Output.PrefersLocalOutput
            && Output.IsReceiverRunning
        )
            await Player.PlayWithRecommendationsAsync(playback, index);
        else
            await Player.PlaySourceAsync(playback, index);
    }

    internal bool IsBlocked { get; set; }
}
