namespace Aura;

/// <summary>The bar at the bottom: song, progress, buttons and volume.</summary>
internal sealed partial class PlayerBar(MainWindow window) : AppScreen(window)
{
    private const int PlayerCoverMs = 380;
    private string _playerCover;
    private string _lastPlayerCover;
    internal long PlayerCoverAt { get; set; }

    /// <summary>The only control in full colour, so that the DJ is easy to find.</summary>
    private void DrawDjButton(float centerX, float middle)
    {
        const float size = 36;
        bool isHovered = Widgets.AddHitArea(centerX - size / 2, middle - size / 2, size, size, () =>
            Window.ToggleOverlay(MainWindow.Overlay.Dj)
        );
        float grow = Widgets.GetHoverAmount(isHovered) - Widgets.GetPressAmount();
        var area = new RectangleF(centerX - size / 2, middle - size / 2, size, size);
        area.Inflate(grow, grow);
        using (var brush = CreateHaloBrush(area))
            Canvas.Graphics.FillEllipse(brush, area);
        if (Window.OpenOverlay == MainWindow.Overlay.Dj)
        {
            using var border = new Pen(ToColor(InkColor), 2);
            Canvas.Graphics.DrawEllipse(border, area);
        }
        DrawRecord(Canvas.Graphics, centerX, middle, 20, Color.Black);
        if (isHovered)
            Widgets.SetTooltip(Translate("Aura DJ"), centerX, middle);
    }

    internal void Draw()
    {
        float y = PlayerTop;
        float centerX = Window.WindowWidth / 2;
        float middle = y + MainWindow.PlayerHeight / 2 + 1;
        Canvas.FillRoundedRect(
            0,
            y,
            Window.WindowWidth,
            MainWindow.PlayerHeight + 1,
            BackgroundColor
        );
        Window.AnimateTrackChange();
        DrawPlayerTrack(y, centerX - 150);
        Widgets.DrawIconButton(
            Icons.Shuffle,
            centerX - 108,
            middle,
            () => RunAndReport(Window.ShuffleQueueAsync),
            16,
            Window.SpotifyShuffle || Window.IsShuffling || Window.IsQueueShuffled
        );
        Widgets.DrawIconButton(
            Icons.Previous,
            centerX - 57,
            middle,
            () => RunAndReport(() => Window.SkipTrackAsync(-1)),
            19
        );
        bool isHovered = Widgets.AddHitArea(centerX - 24, middle - 24, 48, 48, () =>
            RunAndReport(Window.TogglePlaybackAsync)
        );
        if (isHovered)
            Widgets.SetTooltip(Window.DescribeIcon("play"), centerX, middle);
        Canvas.DrawPlayPauseIcon(
            centerX,
            middle,
            Window.IsPlaying,
            InkColor,
            1.25f + .12f * Widgets.GetHoverAmount(isHovered) - .15f * Widgets.GetPressAmount()
        );
        Widgets.DrawIconButton(
            Icons.Next,
            centerX + 57,
            middle,
            () => RunAndReport(() => Window.SkipTrackAsync(1)),
            19
        );
        Widgets.DrawIconButton(
            Window.RepeatMode == 2 ? Icons.RepeatOne : Icons.Repeat,
            centerX + 108,
            middle,
            () => RunAndReport(Window.CycleRepeatModeAsync),
            16,
            Window.RepeatMode != 0
        );
        DrawPlayerTools(middle, centerX + 134);
        int durationMs = Window.CurrentTrack?.Duration ?? 0;
        Widgets.DrawSlider(
            0,
            y + 1,
            Window.WindowWidth,
            durationMs > 0 ? (float)Window.ProgressMs / durationMs : 0,
            fraction => RunAndReport(() => Window.SeekAsync((int)(durationMs * fraction))),
            isAccent: true,
            describe: fraction =>
                Window.CurrentTrack?.Duration > 0
                    ? FormatClock((int)(Window.CurrentTrack.Duration * fraction))
                    : ""
        );
    }

    /// <summary>The cover of the next song comes up and pushes the last one out.</summary>
    private void DrawPlayerCover(string cover, float x, float y, float size)
    {
        if (cover != _playerCover)
        {
            _lastPlayerCover = _playerCover;
            _playerCover = cover;
            PlayerCoverAt = NowMs;
            Motion.Animate(PlayerCoverMs);
        }
        float progress = Motion.GetProgress(PlayerCoverAt, PlayerCoverMs);
        if (progress >= 1 || _lastPlayerCover == null)
        {
            Window.CoverStore.Draw(cover, x, y, size);
            return;
        }
        var state = Canvas.Graphics.Save();
        Canvas.Graphics.SetClip(new RectangleF(x, y, size, size), CombineMode.Intersect);
        Window.CoverStore.Draw(_lastPlayerCover, x, y - size * progress, size);
        Window.CoverStore.Draw(cover, x, y + size * (1 - progress), size);
        Canvas.Graphics.Restore(state);
    }

    private void DrawPlayerTrack(float y, float right)
    {
        float middle = y + MainWindow.PlayerHeight / 2 + 1;
        const float coverSize = 52;
        const float coverX = 14;
        const float textX = coverX + coverSize + 14;
        string cover = (
            Window.CurrentTrack ?? (Window.IsWaitingForTrack ? Window.PreviousTrack : null)
        )?.Cover;
        DrawPlayerCover(cover ?? "", coverX, middle - coverSize / 2, coverSize);
        float shift = (1 - Motion.GetProgress(Window.TrackChangedAt, 245)) * 9;
        float x = textX + shift;
        float room = right - x - 46;
        if (Window.CurrentTrack == null)
        {
            Canvas.DrawLabel(
                Window.IsWaitingForTrack ? Translate("Switching…") : Translate("Nothing playing"),
                x,
                middle - 21,
                room,
                22,
                15,
                InkColor,
                1
            );
            Canvas.DrawLabel(
                Window.IsWaitingForTrack ? "Spotify" : Translate("Choose a song"),
                x,
                middle + 1,
                room,
                20,
                13,
                MutedColor
            );
            return;
        }
        float titleWidth = Math.Min(room, Canvas.MeasureText(Window.CurrentTrack.Title, 15, 1) + 4);
        float artistWidth = Math.Min(room, Canvas.MeasureText(Window.CurrentTrack.Artist, 13) + 4);
        float textWidth = Math.Max(titleWidth, artistWidth);
        if (Widgets.AddHitArea(0, y + 13, textX + titleWidth, 34, () => Navigate(Page.NowPlaying)))
            Widgets.SetTooltip(Translate("Show lyrics"), x + titleWidth / 2, middle);
        Widgets.AddHitArea(0, y + 13, coverX + coverSize, 61, () => Navigate(Page.NowPlaying));
        Window.MenuTargets.Add((new(0, y + 13, x + titleWidth, 61), new(Window.CurrentTrack)));
        Window.DrawSongTitle(
            MainWindow.MarqueeSlot.Player,
            Window.CurrentTrack,
            x,
            middle - 21,
            room,
            22,
            15,
            InkColor
        );
        Window.DrawArtistLink(Window.CurrentTrack, x, middle + 1, room, 20, 13);
        Window.DrawHeart(Window.CurrentTrack, x + textWidth + 26, middle);
    }

    /// <summary>Time, DJ, lyrics, queue, mini player and volume, from right to left.</summary>
    private void DrawPlayerTools(float middle, float left)
    {
        float right = Window.WindowWidth - 26;
        float volumeWidth = Window.WindowWidth < 1010 ? 58 : 84;
        Widgets.DrawSlider(
            right - volumeWidth,
            middle,
            volumeWidth,
            Window.Volume / 100f,
            fraction => RunAndReport(() => Window.SetVolumeAsync((int)Math.Round(fraction * 100))),
            preview: fraction => Window.FollowVolume((int)Math.Round(fraction * 100))
        );
        Window.VolumeArea = new(right - volumeWidth - 44, middle - 20, volumeWidth + 60, 40);
        float x = right - volumeWidth - 26;
        Widgets.DrawIconButton(
            Window.Volume == 0 ? Icons.Muted : Icons.Volume,
            x,
            middle,
            () =>
                RunAndReport(() =>
                    Window.SetVolumeAsync(Window.Volume > 0 ? 0 : Window.LastVolume)
                ),
            17
        );
        Widgets.DrawIconButton(Icons.MiniPlayer, x - 38, middle, Window.MiniPlayer.Toggle, 16);
        Widgets.DrawIconButton(
            Icons.Queue,
            x - 76,
            middle,
            () => Window.ToggleOverlay(MainWindow.Overlay.Queue),
            18,
            Window.OpenOverlay == MainWindow.Overlay.Queue
        );
        Widgets.DrawIconButton(
            Icons.Microphone,
            x - 114,
            middle,
            Window.ToggleNowPlaying,
            17,
            Window.Page == Page.NowPlaying
        );
        DrawDjButton(x - 158, middle);
        float timeRight = x - 196;
        if (Window.CurrentTrack == null)
            return;
        string time =
            FormatClock(Window.ProgressMs) + " / " + FormatClock(Window.CurrentTrack.Duration);
        float timeWidth = Canvas.MeasureText(time, 13) + 4;
        if (timeRight - timeWidth >= left)
            Canvas.DrawLabel(
                time,
                timeRight - timeWidth,
                middle - 12,
                timeWidth,
                24,
                13,
                MutedColor,
                0,
                2
            );
    }
}
