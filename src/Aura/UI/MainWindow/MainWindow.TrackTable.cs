namespace Aura;

internal sealed partial class MainWindow
{
    /// <summary>
    /// Track rows shared by playlists, albums, Liked, the queue, search and artists. Only the
    /// rows inside the window are drawn.
    /// </summary>
    /// <param name="play">Receives the position of the track in the list.</param>
    private void DrawTrackTable(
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
            _canvas.DrawRule(x, y - 1, width);
        int first = Math.Max(0, (int)((TopBarHeight - y) / ScrollStep));
        int last = Math.Min(tracks.Count, (int)MathF.Ceiling((_playerTop - y) / ScrollStep));
        bool isDragging = _draggedListRow >= first && _draggedListRow < last;
        // The dragged row goes last, above the rest.
        for (int step = first; step < last + (isDragging ? 1 : 0); step++)
        {
            int i = step < last ? step : _draggedListRow;
            if (step < last && isDragging && i == _draggedListRow)
                continue;
            float rowY = y + i * ScrollStep + GetRowShift(i);
            if (step == last)
            {
                rowY = GetDraggedRowTop(rowY);
                _canvas.FillRoundedRect(
                    x - RowOverhang,
                    rowY,
                    width + 2 * RowOverhang,
                    ScrollStep,
                    Shade(0x202020),
                    ControlRadius
                );
            }
            bool isSelected = _selectedIds.Contains(tracks[i].Id);
            if (isSelected)
            {
                DrawRowHighlight(x, rowY, width, ScrollStep, .13f);
                _canvas.DrawIcon(Icons.CheckMark, x + 9, rowY + ScrollStep / 2, 13, AccentColor);
            }
            else if (showsNumbers && ShowsDragHandle(i, rowY))
            {
                int row = i;
                bool isHovered = _widgets.AddHitArea(x - 4, rowY, RowNumberWidth, ScrollStep, () =>
                    StartListDrag(row)
                );
                DrawDragHandle(x + 2, rowY + ScrollStep / 2, isHovered || i == _draggedListRow);
                if (isHovered && _draggedListRow < 0)
                    _widgets.SetTooltip(Translate("Drag to move"), x + 9, rowY + ScrollStep / 2);
            }
            else if (showsNumbers)
                _canvas.DrawLabel((i + 1).ToString(), x + 2, rowY, 38, ScrollStep, 13, MutedColor);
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

    private const float MinWidthForAlbum = 690;
    private const float AlbumColumnStart = .52f;
    private const float RowEndWidth = 136;

    /// <param name="right">Right side of the row.</param>
    private static float GetAddedColumnX(float right) => right - RowEndWidth - AddedColumnWidth;

    private void DrawTrackRow(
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
        bool isCurrent = track.Id == _currentTrack?.Id;
        bool showsAlbum = width > MinWidthForAlbum && !showsStreams && _page != Page.Album;
        bool showsAdded = showsAlbum && ShowsAddedColumn(width);
        float right = x + width;
        bool isInside = _widgets.AddHitArea(x, y, width, ScrollStep, () => play(index));
        var row = _widgets.HitAreas[^1].Bounds;
        OfferMenu(track);
        float hover = _widgets.GetHoverAmount(isInside);
        // The controls inside the row have their own areas, but the row must stay highlighted.
        bool isHovered = row.Contains(_widgets.Pointer);
        DrawRowHighlight(
            x - numberWidth,
            y,
            width + numberWidth,
            ScrollStep,
            isHovered ? .08f : .08f * hover
        );

        float textX = x + 44;
        if (showsCovers)
        {
            DrawCover(track.Cover, x, y + 7, 42);
            if (isHovered)
                DrawPlayOverlay(x, y + 7, 42);
            else if (isCurrent)
            {
                _canvas.FillShape(
                    x,
                    y + 7,
                    42,
                    42,
                    Color.FromArgb(150, Color.Black),
                    GetCoverRadius(42)
                );
                DrawEqualizer(x + 16, y + 34, isOnCover: true);
            }
            textX = x + 58;
        }
        else if (isHovered)
            _canvas.DrawPlayPauseIcon(x + 8, y + ScrollStep / 2, false, InkColor, .72f);
        else if (isCurrent)
            DrawEqualizer(x + 2, y + ScrollStep / 2 + 6);
        else if (!_selectedIds.Contains(track.Id))
            _canvas.DrawLabel((index + 1).ToString(), x + 2, y, 38, ScrollStep, 14, MutedColor);

        float textRight = right - durationWidth - actionsWidth - (showsStreams ? 140 : 0);
        float albumX = x + width * AlbumColumnStart;
        float titleWidth = (showsAlbum ? albumX - 20 : textRight) - textX;
        DrawSongTitle(
            MarqueeSlot.HoveredRow,
            track,
            textX,
            y + 8,
            titleWidth,
            22,
            15,
            isCurrent ? AccentColor : InkColor,
            1,
            isHovered
        );
        DrawArtistLink(track, textX, y + 29, titleWidth, 20, 13);
        if (showsAlbum)
            DrawAlbumLink(
                track,
                albumX,
                y,
                (showsAdded ? GetAddedColumnX(right) - 16 : textRight) - albumX,
                ScrollStep
            );
        if (showsAdded)
            _canvas.DrawLabel(
                FormatAdded(track.Added, DateTime.Today),
                GetAddedColumnX(right),
                y,
                AddedColumnWidth,
                ScrollStep,
                13,
                MutedColor
            );
        if (showsStreams)
            _canvas.DrawLabel(
                GetStreamLabel(track),
                textRight,
                y,
                130,
                ScrollStep,
                14,
                MutedColor,
                0,
                2
            );

        bool isLiked = FindSavedEdition(track) != null;
        if (isLiked || isHovered || _savingLikes.Contains(track.Id))
            DrawHeart(track, right - durationWidth - 54, y + ScrollStep / 2);
        if (isHovered)
            _widgets.DrawIconButton(
                Icons.Add,
                right - durationWidth - 18,
                y + ScrollStep / 2,
                () => RunAndReport(() => AddToQueueAsync(track)),
                15
            );
        _canvas.DrawLabel(
            track.Duration == 0 ? "" : FormatClock(track.Duration),
            right - durationWidth,
            y,
            durationWidth - 4,
            ScrollStep,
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
            && _widgets.AddHitArea(
                x,
                y,
                Math.Min(width, _canvas.MeasureText(track.Album, 14) + 6),
                height,
                () =>
                    Navigate(Page.Album, new(track.AlbumId, track.Album, track.Cover, track.Artist))
            );
        _canvas.DrawLabel(track.Album, x, y, width, height, 14, isHovered ? InkColor : MutedColor);
        if (isHovered)
            _canvas.FillGlass(
                x,
                y + height / 2 + 9,
                Math.Min(width, _canvas.MeasureText(track.Album, 14)),
                1,
                .8f
            );
    }

    private static string GetQueueCommand(Song track) =>
        "/queue?uri=" + Uri.EscapeDataString(track.Id);

    private async Task AddToQueueAsync(Song track)
    {
        if (TryAddToPendingQueue([track]))
            ShowToast(Translate("Added to the queue."), 4);
        else
            await SendPlayerCommandAsync(GetQueueCommand(track), "POST");
    }
}
