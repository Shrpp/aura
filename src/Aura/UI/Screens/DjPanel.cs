namespace Aura;

/// <summary>
/// The panel that starts the DJ: how much to discover and which song comes first.
/// </summary>
internal sealed partial class DjPanel(MainWindow window) : AppScreen(window)
{
    private const float PanelMargin = 28;
    private const float PanelHeight = 462;
    private const float PermissionRowHeight = 46;
    private const float LevelDurationMs = 220;
    private DjLevel _previousLevel;
    private long _levelChangedAt;
    internal float Height => PanelHeight + (Spotify.CanReadTop ? 0 : PermissionRowHeight);

    private bool IsPlaying => Player.IsPlaying && Player.Source?.IsDj == true;

    internal void Draw(float x, float y, float width)
    {
        float left = x + PanelMargin;
        float room = width - 2 * PanelMargin;
        var opener = Dj.GetNextOpener();

        DrawMixCover(IsPlaying ? Player.CurrentTrack : opener, left + room - 132, y + 58, 132);
        Canvas.DrawLabel(Translate("Aura DJ"), left, y + 22, 240, 24, 14, MutedColor, 1);
        // The day and the part of the day go on separate lines, next to the cover.
        string[] moment = HomeScreen.GetMomentName(DateTime.Now).Split(' ', 2);
        for (int i = 0; i < moment.Length; i++)
            Canvas.DrawLabel(moment[i], left - 1, y + 74 + 42 * i, room - 150, 46, 34, InkColor, 2);

        DrawLevels(left, y + 222, room);
        Canvas.DrawRule(left, y + 300, room);
        DrawOpener(opener, left, y + 313, room);
        DrawButtons(left, y + 376, room);

        float bottom = y + 430;
        if (!Spotify.CanReadTop)
        {
            DrawPermission(left, bottom, room);
            bottom += PermissionRowHeight;
        }
        DrawVoiceDjLink(left, bottom);
        if (Player.Source is { IsDj: true, Items.Count: > 0 } && !Dj.IsBuilding)
            DrawSaveLink(left + room, bottom);
    }

    /// <summary>The first cover of the mix, or the mark of Aura until there is one.</summary>
    private void DrawMixCover(Song track, float x, float y, float size)
    {
        if (!string.IsNullOrEmpty(track?.Cover))
        {
            Window.CoverStore.Draw(track.Cover, x, y, size);
            return;
        }
        Canvas.FillRoundedRect(x, y, size, size, 0x000000, GetCoverRadius(size));
        DrawLogo(Canvas.Graphics, x + size * .28f, y + size * .28f, size * .44f);
    }

    /// <summary>A line with three stops, from the user's own music to new music.</summary>
    private void DrawLevels(float left, float y, float room)
    {
        const float handle = 18;
        float step = room / 2;
        float moved = Motion.GetProgress(_levelChangedAt, LevelDurationMs);
        float position = (int)_previousLevel + ((int)Dj.Taste.Level - (int)_previousLevel) * moved;
        float handleX = left + handle / 2 + position * (room - handle) / 2;

        Canvas.FillRoundedRect(left, y - 1.5f, room, 3, Shade(0x333333), 1.5f);
        var filled = new RectangleF(left, y - 1.5f, Math.Max(3, handleX - left), 3);
        // The colours belong to the whole line, so more of them appear as the level rises.
        using (var halo = CreateHaloBrush(new RectangleF(left, y - 1.5f, room, 3)))
            Canvas.Graphics.FillRectangle(halo, filled);
        for (int i = 0; i < Dj.Levels.Length; i++)
        {
            var (level, name) = Dj.Levels[i];
            bool isSelected = Dj.Taste.Level == level;
            float stopX = left + handle / 2 + i * (room - handle) / 2;
            float areaX = Math.Clamp(stopX - step / 2, left, left + room - step / 2);
            float areaWidth = i == 1 ? step : step / 2;
            bool isHovered = Widgets.AddHitArea(areaX, y - 16, areaWidth, 50, () =>
                SetLevel(level)
            );
            float hover = Widgets.GetHoverAmount(isHovered);
            Canvas.FillRoundedRect(
                stopX - 3,
                y - 3,
                6,
                6,
                BlendRgb(Shade(0x5a5a5a), InkColor, hover),
                3
            );
            int color = BlendRgb(isSelected ? InkColor : MutedColor, InkColor, hover);
            Canvas.DrawLabel(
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
        Canvas.FillRoundedRect(
            handleX - handle / 2,
            y - handle / 2,
            handle,
            handle,
            InkColor,
            handle / 2
        );
        Canvas.DrawLabel(DescribeLevel(Dj.Taste.Level), left, y + 40, room, 24, 14, MutedColor);
    }

    private static string DescribeLevel(DjLevel level) =>
        level switch
        {
            DjLevel.Familiar => Translate(
                "Only your music: liked songs, playlists and most played."
            ),
            DjLevel.Balanced => Translate("Three songs of yours and two new in every five."),
            _ => Translate("One song of yours and four new in every five."),
        };

    private void DrawOpener(Song opener, float left, float y, float room)
    {
        const float size = 44;
        if (opener == null)
        {
            Canvas.DrawLabel(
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
        Window.CoverStore.Draw(opener.Cover, left, y, size);
        float textX = left + size + 14;
        float textRoom = room - size - 14 - 44;
        Canvas.DrawLabel(
            string.Format(Translate("Starts with {0}"), opener.PrimaryArtist),
            textX,
            y + 1,
            textRoom,
            20,
            13,
            MutedColor
        );
        Canvas.DrawLabel(opener.Title, textX, y + 20, textRoom, 24, 15, InkColor, 1);
        if (!Dj.IsBuilding)
        {
            Widgets.DrawIconButton(
                Icons.Refresh,
                left + room - 16,
                y + size / 2,
                Dj.PlanDailyMix,
                16
            );
            if (Widgets.TooltipText == Translate("Refresh"))
                Widgets.TooltipText = Translate("Another song to start with");
        }
    }

    private void DrawButtons(float left, float y, float room)
    {
        const float height = 44;
        const float likedWidth = 152;
        const float gap = 10;
        if (Dj.IsBuilding)
        {
            Canvas.DrawLabel(
                Dj.PoolSize == 0
                    ? Translate("Reading your library…")
                    : string.Format(
                        CurrentCulture,
                        Translate("Choosing from {0} songs…"),
                        Dj.PoolSize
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
        Widgets.DrawButton(
            IsPlaying ? Translate("New mix") : Translate("Start"),
            left,
            y,
            room - likedWidth - gap,
            () => RunAndReport(() => Dj.StartAsync(false)),
            height: height,
            showsPlay: true
        );
        Widgets.DrawButton(
            Translate("Liked Songs only"),
            left + room - likedWidth,
            y,
            likedWidth,
            () => RunAndReport(() => Dj.StartAsync(true)),
            false,
            height
        );
    }

    private void DrawPermission(float left, float y, float room)
    {
        const float buttonWidth = 132;
        Canvas.DrawLabel(Translate("Use your top songs"), left, y, room, 36, 14, MutedColor);
        Widgets.DrawButton(
            Translate("Allow"),
            left + room - buttonWidth,
            y,
            buttonWidth,
            () => RunAndReport(Window.GuideScreen.RequestSignInAsync),
            false,
            34
        );
    }

    /// <summary>Spotify only offers its own DJ, the one that speaks, in its application.</summary>
    private void DrawVoiceDjLink(float left, float y) =>
        DrawLink(Translate("Open Spotify's DJ with voice"), left, y, () =>
            OpenUrl("https://open.spotify.com/search/DJ")
        );

    private void DrawSaveLink(float right, float y)
    {
        string label = Translate("Save this mix");
        DrawLink(label, right - Canvas.MeasureText(label, 13), y, () =>
            Window.PlaylistEditor.SaveAsPlaylist(Player.Source.Items)
        );
    }

    private void DrawLink(string label, float left, float y, Action click)
    {
        float width = Canvas.MeasureText(label, 13) + 4;
        bool isHovered = Widgets.AddHitArea(left - 6, y, width + 12, 26, click);
        int color = BlendRgb(FaintColor, InkColor, Widgets.GetHoverAmount(isHovered));
        Canvas.DrawLabel(label, left, y, width, 26, 13, color);
        if (isHovered)
            Canvas.FillRoundedRect(left, y + 23, width - 4, 1, color);
    }

    internal void SetLevel(DjLevel level)
    {
        if (Dj.Taste.Level == level)
            return;
        _previousLevel = Dj.Taste.Level;
        _levelChangedAt = NowMs;
        Motion.Animate((int)LevelDurationMs + 20);
        Dj.Taste.Level = level;
        Dj.SaveTaste();
        Dj.PlanDailyMix();
    }

    internal void ShowStarted(List<Song> order) =>
        ShowToast(
            new Toast(
                Translate("Mix ready"),
                MainWindow.FormatTrackCount(order.Count),
                order[0].Cover,
                Translate("View queue"),
                () =>
                {
                    if (Window.OpenOverlay != MainWindow.Overlay.Queue)
                        Window.ToggleOverlay(MainWindow.Overlay.Queue);
                }
            ),
            6
        );
}
