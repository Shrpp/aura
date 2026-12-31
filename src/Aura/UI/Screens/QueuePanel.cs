using System.Drawing.Text;

namespace Aura;

/// <summary>The songs that follow, as a panel over the player and as a page.</summary>
internal sealed partial class QueuePanel(MainWindow window) : AppScreen(window)
{
    internal int ScrollLimit { get; set; }
    internal bool ShowingSourceList { get; set; }

    internal int Scroll { get; set; }

    internal void Draw(float x, float y, float w, int rows)
    {
        PlaybackSource source = Player.Source;
        if (source == null || source.Items.Count == 0)
        {
            ShowingSourceList = false;
            source = null;
        }
        void ShowList(bool sourceList)
        {
            ShowingSourceList = sourceList;
            Scroll = 0;
        }
        float tabX = Widgets.DrawTab(
            Translate("Queue"),
            x + 24,
            y + 14,
            !ShowingSourceList,
            () => ShowList(false),
            17
        );
        if (source != null)
            Widgets.DrawTab(
                Translate("List"),
                tabX,
                y + 14,
                ShowingSourceList,
                () => ShowList(true),
                17
            );
        Widgets.DrawIconButton(
            Icons.Shuffle,
            x + w - 72,
            y + 33,
            () => RunAndReport(ShuffleAsync),
            16,
            Player.IsShuffling || Player.IsQueueShuffled
        );
        var current = Player.CurrentTrack;
        if (current != null)
            Widgets.DrawIconButton(
                Icons.SaveList,
                x + w - 114,
                y + 33,
                Window.PlaylistEditor.SaveQueueAsPlaylist,
                16
            );
        Canvas.DrawRule(x + 1, y + 66, w - 2);
        if (current != null)
        {
            Widgets.AddHitArea(x + 1, y + 67, w - 2, 74, () =>
                RunAndReport(Player.TogglePlaybackAsync)
            );
            Window.CoverStore.Draw(current.Cover, x + 24, y + 78, 52);
            Window.DrawSongTitle(
                MainWindow.MarqueeSlot.Overlay,
                current,
                x + 92,
                y + 81,
                w - 160,
                24,
                16,
                Window.Backdrop.AccentColor
            );
            Canvas.DrawLabel(current.Artist, x + 92, y + 105, w - 160, 20, 13, MutedColor);
            Window.DrawEqualizer(x + w - 38, y + 110);
        }
        else
            Canvas.DrawLabel(
                Player.IsWaitingForTrack ? Translate("Switching…") : Translate("Nothing playing"),
                x + 24,
                y + 67,
                w - 66,
                74,
                15,
                MutedColor,
                1
            );
        Canvas.DrawRule(x + 1, y + 141, w - 2);
        var list = ShowingSourceList ? source.Items : Player.Upcoming;
        // Extra row that separates the user's queue from Spotify's recommendations.
        int recommendedStart = ShowingSourceList ? list.Count : Player.FindRecommendedStart();
        bool hasDivider = recommendedStart > 0 && recommendedStart < list.Count;
        int rowCount = list.Count + (hasDivider ? 1 : 0);
        string section =
            ShowingSourceList ? source.Name
            : Player.PendingShuffle != null
                ? Player.IsPlaying ? Translate("After this song")
                    : Translate("When you resume")
            : Player.IsShuffling ? Translate("Shuffling…")
            : Player.IsLoadingQueue && list.Count == 0 ? Translate("Syncing queue…")
            : list.Count > 0 && Scroll >= recommendedStart ? Translate("Recommended for you")
            : Translate("Up next");
        Canvas.DrawLabel(section, x + 24, y + 143, w - 104, 33, 13, MutedColor, 1);
        Canvas.DrawLabel(list.Count.ToString(), x + w - 82, y + 143, 56, 33, 13, MutedColor, 0, 2);
        ScrollLimit = Math.Max(0, rowCount - rows);
        Scroll = Math.Clamp(Scroll, 0, ScrollLimit);
        if (list.Count == 0 && !Player.IsLoadingQueue && !Player.IsShuffling)
        {
            Canvas.DrawLabel(
                Translate("Your queue is empty"),
                x + 24,
                y + 188,
                w - 48,
                44,
                24,
                InkColor,
                2
            );
            Widgets.DrawButton(
                Translate("View playlists"),
                x + 24,
                y + 244,
                165,
                () => Navigate(Spotify.Connected ? Page.Playlists : Page.Settings),
                false
            );
        }
        RowsTop = y + 172;
        int lastRow = Math.Min(rowCount, Scroll + rows);
        int draggedRow =
            DraggedRow < 0 || ShowingSourceList ? -1
            : hasDivider && DraggedRow >= recommendedStart ? DraggedRow + 1
            : DraggedRow;
        // The dragged row goes last, above the rest.
        var order = Enumerable
            .Range(Scroll, Math.Max(0, lastRow - Scroll))
            .OrderBy(row => row == draggedRow);
        foreach (int i in order)
        {
            float top = y + 172 + 56 * (i - Scroll);
            if (hasDivider && i == recommendedStart)
            {
                Canvas.DrawLabel(
                    Translate("Recommended for you"),
                    x + 24,
                    top + 16,
                    w - 60,
                    33,
                    13,
                    MutedColor,
                    1
                );
                continue;
            }
            int index = hasDivider && i > recommendedStart ? i - 1 : i;
            var track = list[index];
            bool fromList = ShowingSourceList;
            bool isDragged = !fromList && index == DraggedRow;
            if (!fromList)
                top += Window.GetRowShift(index);
            if (isDragged)
            {
                top = Math.Clamp(
                    Window.GetDraggedRowTop(top),
                    y + 150,
                    Window.OverlayBounds.Bottom - MainWindow.ScrollStep
                );
                Canvas.FillRoundedRect(
                    x + 12,
                    top,
                    w - 30,
                    MainWindow.ScrollStep,
                    Shade(0x202020),
                    ControlRadius
                );
            }
            bool isHovered = Widgets.AddHitArea(x + 1, top, w - 14, MainWindow.ScrollStep, () =>
            {
                Window.CloseOverlay();
                RunAndReport(() =>
                    fromList
                        ? Player.PlaySourceAsync(source, index)
                        : Player.PlayFromQueueAsync(track, index)
                );
            });
            var row = Widgets.HitAreas[^1].Bounds;
            Window.OfferMenu(track, fromList ? -1 : index);
            float highlight = isDragged ? 2 : Widgets.GetHoverAmount(isHovered);
            Canvas.FillGlass(
                x + 12,
                top,
                w - 30,
                MainWindow.ScrollStep,
                .08f * highlight,
                ControlRadius
            );
            bool isPointed = isDragged || row.Contains(Widgets.Pointer);
            bool showsTools = !fromList && isPointed;
            bool showsHeart = isPointed || Window.FindSavedEdition(track) != null;
            float textWidth = w - (showsHeart ? 216 : 170);
            Window.CoverStore.Draw(track.Cover, x + 24, top + 7, 42);
            if (isHovered)
                Window.DrawPlayOverlay(x + 24, top + 7, 42);
            Window.DrawSongTitle(
                MainWindow.MarqueeSlot.HoveredRow,
                track,
                x + 82,
                top + 7,
                textWidth,
                22,
                15,
                fromList && track.Id == current?.Id ? Window.Backdrop.AccentColor : InkColor,
                1,
                isHovered
            );
            Canvas.DrawLabel(track.Artist, x + 82, top + 29, textWidth, 19, 13, MutedColor);
            if (showsHeart)
                Window.DrawHeart(track, x + w - 112, top + MainWindow.ScrollStep / 2);
            if (showsTools)
                DrawRowTools(index, x + w - 14, top);
            else
                Canvas.DrawLabel(
                    FormatClock(track.Duration),
                    x + w - 80,
                    top,
                    54,
                    MainWindow.ScrollStep,
                    13,
                    MutedColor,
                    0,
                    2
                );
        }
        if (ScrollLimit > 0)
            DrawScrollbar(x + w - 9, y + 177, 56 * rows - 10, rows, rowCount);
    }

    private void DrawScrollbar(float x, float y, float height, int rows, int rowCount)
    {
        float thumbHeight = Math.Max(25, height * rows / rowCount);
        Canvas.FillGlass(
            x,
            y + (height - thumbHeight) * Scroll / ScrollLimit,
            3,
            thumbHeight,
            .35f,
            1.5f
        );
        Widgets.AddHitArea(x - 6, y, 15, height, () =>
        {
            float fraction = (Widgets.Pointer.Y - y - thumbHeight / 2) / (height - thumbHeight);
            Scroll = (int)Math.Round(ScrollLimit * Math.Clamp(fraction, 0, 1));
        });
    }

    internal void DrawPage()
    {
        const float headerHeight = 88;
        float y = Window.BeginScroll(
            headerHeight + Player.Upcoming.Count * MainWindow.ScrollStep + 44
        );
        Canvas.DrawLabel(Translate("Queue"), ContentLeft, y + 12, 500, 52, 38, InkColor, 2);
        Window.TrackListScreen.DrawTrackTable(
            Player.Upcoming,
            ContentLeft,
            y + headerHeight,
            ContentWidth,
            index =>
                RunAndReport(() =>
                    Window.TrackListScreen.PlayFromListAsync(
                        Player.Upcoming[index],
                        Player.Upcoming,
                        index
                    )
                ),
            true
        );
        Window.EndScroll();
        if (Player.Upcoming.Count == 0)
            Window.DrawEmptyState(
                Translate("Your queue is empty"),
                Translate("Choose a song and the music continues."),
                Translate("View my collection"),
                () => Navigate(Spotify.Connected ? Page.Playlists : Page.Settings)
            );
    }

    /// <summary>
    /// The queue has another order. After an edit, the user stays where they were.
    /// </summary>
    internal void ShowFromTop()
    {
        ShowingSourceList = false;
        if (!Player.IsQueueEdited)
            Scroll = 0;
    }

    internal void Open()
    {
        if (Window.OpenOverlay != MainWindow.Overlay.Queue)
            Window.ToggleOverlay(MainWindow.Overlay.Queue, false);
    }

    /// <summary>Shuffles the list of this page or, without one, the list that plays.</summary>
    internal Task ShuffleAsync()
    {
        bool usesPage =
            Window.Tracks.Count > 0
            && (
                Window.Page is Page.Playlist or Page.Album or Page.Liked or Page.Artist
                || Window.Page == Page.Search && Window.SearchScreen.SearchCategory == 1
            );
        if (!usesPage)
            return Player.ShuffleAsync(null);
        var tracks = Window.TrackListScreen.CanFilterList
            ? Window.TrackListScreen.ShownTracks
            : Window.Tracks;
        // A long list is on screen only as far as the user went down. A filter asks for it whole.
        string path =
            !Window.HasMoreTracks || Window.TrackListScreen.ListView.IsRefined ? null
            : Window.Page == Page.Liked ? PlaybackSource.LikedPath
            : Window.Page == Page.Playlist ? PlaybackSource.GetPlaylistPath(Window.CurrentItem.Id)
            : null;
        return Player.ShuffleAsync(
            new(Window.TopBar.GetPageCaption(), null, tracks.ToList(), ListPath: path)
        );
    }
}
