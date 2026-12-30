namespace Aura;

internal sealed partial class TrackListScreen
{
    private const float MinWidthForAlbum = 690;
    private const float AlbumColumnStart = .52f;
    private const float RowEndWidth = 136;

    /// <summary>
    /// Track rows shared by playlists, albums, Liked, the queue, search and artists. Only the
    /// rows inside the window are drawn.
    /// </summary>
    /// <param name="play">Receives the position of the track in the list.</param>
    internal void DrawTrackTable(
        IReadOnlyList<Song> tracks,
        float x,
        float y,
        float width,
        Action<int> play,
        bool showsCovers = false,
        bool showsStreams = false,
        bool showsNumbers = false
    )
    {
        float numberWidth = showsNumbers ? RowNumberWidth : 0;
        if (showsNumbers)
            Canvas.DrawRule(x, y - 1, width);
        int first = Math.Max(0, (int)((MainWindow.TopBarHeight - y) / MainWindow.ScrollStep));
        int last = Math.Min(
            tracks.Count,
            (int)MathF.Ceiling((PlayerTop - y) / MainWindow.ScrollStep)
        );
        bool isDragging = DraggedListRow >= first && DraggedListRow < last;
        // The dragged row goes last, above the rest.
        for (int step = first; step < last + (isDragging ? 1 : 0); step++)
        {
            int i = step < last ? step : DraggedListRow;
            if (step < last && isDragging && i == DraggedListRow)
                continue;
            float rowY = y + i * MainWindow.ScrollStep + Window.GetRowShift(i);
            if (step == last)
            {
                rowY = Window.GetDraggedRowTop(rowY);
                Canvas.FillRoundedRect(
                    x - MainWindow.RowOverhang,
                    rowY,
                    width + 2 * MainWindow.RowOverhang,
                    MainWindow.ScrollStep,
                    Shade(0x202020),
                    ControlRadius
                );
            }
            bool isSelected = SelectedIds.Contains(tracks[i].Id);
            if (isSelected)
            {
                Window.DrawRowHighlight(x, rowY, width, MainWindow.ScrollStep, .13f);
                Canvas.DrawIcon(
                    Icons.CheckMark,
                    x + 9,
                    rowY + MainWindow.ScrollStep / 2,
                    13,
                    Window.Backdrop.AccentColor
                );
            }
            else if (showsNumbers && ShowsDragHandle(i, rowY))
            {
                int row = i;
                bool isHovered = Widgets.AddHitArea(
                    x - 4,
                    rowY,
                    RowNumberWidth,
                    MainWindow.ScrollStep,
                    () => StartListDrag(row)
                );
                DrawDragHandle(
                    x + 2,
                    rowY + MainWindow.ScrollStep / 2,
                    isHovered || i == DraggedListRow
                );
                if (isHovered && DraggedListRow < 0)
                    Widgets.SetTooltip(
                        Translate("Drag to move"),
                        x + 9,
                        rowY + MainWindow.ScrollStep / 2
                    );
            }
            else if (showsNumbers)
                Canvas.DrawLabel(
                    (i + 1).ToString(),
                    x + 2,
                    rowY,
                    38,
                    MainWindow.ScrollStep,
                    13,
                    MutedColor
                );
            DrawTrackRow(
                tracks[i],
                i,
                x + numberWidth,
                rowY,
                width - numberWidth,
                numberWidth,
                play,
                showsCovers,
                showsStreams
            );
        }
    }

    /// <param name="right">Right side of the row.</param>
    private static float GetAddedColumnX(float right) => right - RowEndWidth - AddedColumnWidth;

    internal void DrawTrackRow(
        Song track,
        int index,
        float x,
        float y,
        float width,
        float numberWidth,
        Action<int> play,
        bool showsCovers,
        bool showsStreams
    )
    {
        const float durationWidth = 52;
        const float actionsWidth = 84;
        bool isCurrent = track.Id == Player.CurrentTrack?.Id;
        bool showsAlbum = width > MinWidthForAlbum && !showsStreams && Window.Page != Page.Album;
        bool showsAdded = showsAlbum && ShowsAddedColumn(width);
        float right = x + width;
        bool isInside = Widgets.AddHitArea(x, y, width, MainWindow.ScrollStep, () => play(index));
        var row = Widgets.HitAreas[^1].Bounds;
        Window.OfferMenu(track);
        float hover = Widgets.GetHoverAmount(isInside);
        // The controls inside the row have their own areas, but the row must stay highlighted.
        bool isHovered = row.Contains(Widgets.Pointer);
        Window.DrawRowHighlight(
            x - numberWidth,
            y,
            width + numberWidth,
            MainWindow.ScrollStep,
            isHovered ? .08f : .08f * hover
        );

        float textX = x + 44;
        if (showsCovers)
        {
            DrawCover(track.Cover, x, y + 7, 42);
            if (isHovered)
                Window.DrawPlayOverlay(x, y + 7, 42);
            else if (isCurrent)
            {
                Canvas.FillShape(
                    x,
                    y + 7,
                    42,
                    42,
                    Color.FromArgb(150, Color.Black),
                    GetCoverRadius(42)
                );
                Window.DrawEqualizer(x + 16, y + 34, isOnCover: true);
            }
            textX = x + 58;
        }
        else if (isHovered)
            Canvas.DrawPlayPauseIcon(x + 8, y + MainWindow.ScrollStep / 2, false, InkColor, .72f);
        else if (isCurrent)
            Window.DrawEqualizer(x + 2, y + MainWindow.ScrollStep / 2 + 6);
        else if (!SelectedIds.Contains(track.Id))
            Canvas.DrawLabel(
                (index + 1).ToString(),
                x + 2,
                y,
                38,
                MainWindow.ScrollStep,
                14,
                MutedColor
            );

        float textRight = right - durationWidth - actionsWidth - (showsStreams ? 140 : 0);
        float albumX = x + width * AlbumColumnStart;
        float titleWidth = (showsAlbum ? albumX - 20 : textRight) - textX;
        Window.DrawSongTitle(
            MainWindow.MarqueeSlot.HoveredRow,
            track,
            textX,
            y + 8,
            titleWidth,
            22,
            15,
            isCurrent ? Window.Backdrop.AccentColor : InkColor,
            1,
            isHovered
        );
        Window.DrawArtistLink(track, textX, y + 29, titleWidth, 20, 13);
        if (showsAlbum)
            DrawAlbumLink(
                track,
                albumX,
                y,
                (showsAdded ? GetAddedColumnX(right) - 16 : textRight) - albumX,
                MainWindow.ScrollStep
            );
        if (showsAdded)
            Canvas.DrawLabel(
                FormatAdded(track.Added, DateTime.Today),
                GetAddedColumnX(right),
                y,
                AddedColumnWidth,
                MainWindow.ScrollStep,
                13,
                MutedColor
            );
        if (showsStreams)
            Canvas.DrawLabel(
                Window.StreamCountsScreen.GetLabel(track),
                textRight,
                y,
                130,
                MainWindow.ScrollStep,
                14,
                MutedColor,
                0,
                2
            );

        bool isLiked = Window.FindSavedEdition(track) != null;
        if (isLiked || isHovered || LikedSongs.IsSaving(track))
            Window.DrawHeart(track, right - durationWidth - 54, y + MainWindow.ScrollStep / 2);
        if (isHovered)
            Widgets.DrawIconButton(
                Icons.Add,
                right - durationWidth - 18,
                y + MainWindow.ScrollStep / 2,
                () => RunAndReport(() => Player.AddToQueueAsync(track)),
                15
            );
        Canvas.DrawLabel(
            track.Duration == 0 ? "" : FormatClock(track.Duration),
            right - durationWidth,
            y,
            durationWidth - 4,
            MainWindow.ScrollStep,
            14,
            MutedColor,
            0,
            2
        );
    }

    private void DrawAlbumLink(Song track, float x, float y, float width, float height)
    {
        bool isHovered =
            IsValidId(track.AlbumId)
            && Widgets.AddHitArea(
                x,
                y,
                Math.Min(width, Canvas.MeasureText(track.Album, 14) + 6),
                height,
                () =>
                    Navigate(Page.Album, new(track.AlbumId, track.Album, track.Cover, track.Artist))
            );
        Canvas.DrawLabel(track.Album, x, y, width, height, 14, isHovered ? InkColor : MutedColor);
        if (isHovered)
            Canvas.FillGlass(
                x,
                y + height / 2 + 9,
                Math.Min(width, Canvas.MeasureText(track.Album, 14)),
                1,
                .8f
            );
    }
}
