namespace Aura;

/// <summary>The panel that starts the DJ: how much to discover and which track comes first.</summary>
internal sealed partial class MainWindow
{
    private const float DjPanelMargin = 28;
    private const float DjPanelHeight = 462;
    private const float DjPermissionRowHeight = 46;
    private const float DjLevelDurationMs = 220;

    private DjLevel _previousDjLevel;
    private long _djLevelChangedAt;

    private float DjOverlayHeight =>
        DjPanelHeight + (_spotify.CanReadTop ? 0 : DjPermissionRowHeight);

    private bool IsDjPlaying => _isPlaying && _playbackSource?.Name == DjSourceName;

    private void DrawDjOverlay(float x, float y, float width)
    {
        float left = x + DjPanelMargin;
        float room = width - 2 * DjPanelMargin;
        var opener = GetNextOpener();

        DrawDjCover(IsDjPlaying ? _currentTrack : opener, left + room - 132, y + 58, 132);
        _canvas.DrawLabel(Translate("Aura DJ"), left, y + 22, 240, 24, 14, MutedColor, 1);
        // The day and the part of the day go on separate lines, next to the cover.
        string[] moment = GetMomentName(DateTime.Now).Split(' ', 2);
        for (int i = 0; i < moment.Length; i++)
            _canvas.DrawLabel(
                moment[i],
                left - 1,
                y + 74 + 42 * i,
                room - 150,
                46,
                34,
                InkColor,
                2
            );

        DrawDjLevels(left, y + 222, room);
        _canvas.DrawRule(left, y + 300, room);
        DrawDjOpener(opener, left, y + 313, room);
        DrawDjButtons(left, y + 376, room);

        float bottom = y + 430;
        if (!_spotify.CanReadTop)
        {
            DrawDjPermission(left, bottom, room);
            bottom += DjPermissionRowHeight;
        }
        DrawVoiceDjLink(left, bottom);
    }

    /// <summary>The first cover of the mix, or the mark of Aura until there is one.</summary>
    private void DrawDjCover(Song track, float x, float y, float size)
    {
        if (!string.IsNullOrEmpty(track?.Cover))
        {
            DrawCover(track.Cover, x, y, size);
            return;
        }
        _canvas.FillRoundedRect(x, y, size, size, 0x000000, GetCoverRadius(size));
        DrawLogo(_canvas.Graphics, x + size * .28f, y + size * .28f, size * .44f);
    }

    /// <summary>A line with three stops, from the user's own music to new music.</summary>
    private void DrawDjLevels(float left, float y, float room)
    {
        const float handle = 18;
        float step = room / 2;
        float moved = _motion.GetProgress(_djLevelChangedAt, DjLevelDurationMs);
        float position = (int)_previousDjLevel + ((int)Taste.Level - (int)_previousDjLevel) * moved;
        float handleX = left + handle / 2 + position * (room - handle) / 2;

        _canvas.FillRoundedRect(left, y - 1.5f, room, 3, Shade(0x333333), 1.5f);
        var filled = new RectangleF(left, y - 1.5f, Math.Max(3, handleX - left), 3);
        // The colours belong to the whole line, so more of them appear as the level rises.
        using (var halo = CreateHaloBrush(new RectangleF(left, y - 1.5f, room, 3)))
            _canvas.Graphics.FillRectangle(halo, filled);
        for (int i = 0; i < DjLevels.Length; i++)
        {
            var (level, name) = DjLevels[i];
            bool isSelected = Taste.Level == level;
            float stopX = left + handle / 2 + i * (room - handle) / 2;
            float areaX = Math.Clamp(stopX - step / 2, left, left + room - step / 2);
            float areaWidth = i == 1 ? step : step / 2;
            bool isHovered = _widgets.AddHitArea(areaX, y - 16, areaWidth, 50, () =>
                SetDjLevel(level)
            );
            float hover = _widgets.GetHoverAmount(isHovered);
            _canvas.FillRoundedRect(
                stopX - 3,
                y - 3,
                6,
                6,
                BlendRgb(Shade(0x5a5a5a), InkColor, hover),
                3
            );
            int color = BlendRgb(isSelected ? InkColor : MutedColor, InkColor, hover);
            _canvas.DrawLabel(
                name,
                areaX,
                y + 12,
                areaWidth,
                24,
                15,
                color,
                1,
                i == 0 ? 0
                    : i == 1 ? 1
                    : 2
            );
        }
        _canvas.FillRoundedRect(
            handleX - handle / 2,
            y - handle / 2,
            handle,
            handle,
            InkColor,
            handle / 2
        );
        _canvas.DrawLabel(DescribeDjLevel(Taste.Level), left, y + 40, room, 24, 14, MutedColor);
    }

    private static string DescribeDjLevel(DjLevel level) =>
        level switch
        {
            DjLevel.Familiar => Translate(
                "Only your music: liked songs, playlists and most played."
            ),
            DjLevel.Balanced => Translate("Your music, with one new song in every five."),
            _ => Translate("Mostly discoveries, about three in every five."),
        };

    private void DrawDjOpener(Song opener, float left, float y, float room)
    {
        const float size = 44;
        if (opener == null)
        {
            _canvas.DrawLabel(
                Translate("The DJ will choose the first song when it starts."),
                left,
                y,
                room,
                size,
                14,
                MutedColor
            );
            return;
        }
        DrawCover(opener.Cover, left, y, size);
        float textX = left + size + 14;
        float textRoom = room - size - 14 - 44;
        _canvas.DrawLabel(
            string.Format(Translate("Starts with {0}"), opener.PrimaryArtist),
            textX,
            y + 1,
            textRoom,
            20,
            13,
            MutedColor
        );
        _canvas.DrawLabel(opener.Title, textX, y + 20, textRoom, 24, 15, InkColor, 1);
        if (!_isBuildingDj)
        {
            _widgets.DrawIconButton(
                Icons.Refresh,
                left + room - 16,
                y + size / 2,
                PlanDailyMix,
                16
            );
            if (_widgets.TooltipText == Translate("Refresh"))
                _widgets.TooltipText = Translate("Another song to start with");
        }
    }

    private void DrawDjButtons(float left, float y, float room)
    {
        const float height = 44;
        const float likedWidth = 152;
        const float gap = 10;
        if (_isBuildingDj)
        {
            _canvas.DrawLabel(
                _djPoolSize == 0
                    ? Translate("Reading your library…")
                    : string.Format(
                        CurrentCulture,
                        Translate("Choosing from {0} songs…"),
                        _djPoolSize
                    ),
                left,
                y,
                room,
                height,
                15,
                InkColor,
                1
            );
            return;
        }
        _widgets.DrawButton(
            IsDjPlaying ? Translate("New mix") : Translate("Start"),
            left,
            y,
            room - likedWidth - gap,
            () => RunAndReport(() => StartDjAsync(false)),
            height: height,
            showsPlay: true
        );
        _widgets.DrawButton(
            Translate("Liked Songs only"),
            left + room - likedWidth,
            y,
            likedWidth,
            () => RunAndReport(() => StartDjAsync(true)),
            false,
            height
        );
    }

    private void DrawDjPermission(float left, float y, float room)
    {
        const float buttonWidth = 132;
        _canvas.DrawLabel(Translate("Use your top songs"), left, y, room, 36, 14, MutedColor);
        _widgets.DrawButton(
            Translate("Allow"),
            left + room - buttonWidth,
            y,
            buttonWidth,
            () => RunAndReport(RequestSignInAsync),
            false,
            34
        );
    }

    /// <summary>Spotify only offers its own DJ, the one that speaks, in its application.</summary>
    private void DrawVoiceDjLink(float left, float y)
    {
        string label = Translate("Open Spotify's DJ with voice");
        float width = _canvas.MeasureText(label, 13) + 4;
        bool isHovered = _widgets.AddHitArea(left - 6, y, width + 12, 26, () =>
            OpenUrl("https://open.spotify.com/search/DJ")
        );
        int color = BlendRgb(FaintColor, InkColor, _widgets.GetHoverAmount(isHovered));
        _canvas.DrawLabel(label, left, y, width, 26, 13, color);
        if (isHovered)
            _canvas.FillRoundedRect(left, y + 23, width - 4, 1, color);
    }
}
