namespace Aura;

/// <summary>The bar at the bottom: song, progress, buttons and volume.</summary>
internal sealed partial class PlayerBar(MainWindow window) : AppScreen(window)
{
    private const int PlayerCoverMs = 380;
    private string _playerCover;
    private string _lastPlayerCover;
    internal long PlayerCoverAt { get; set; }

    /// <summary>
    /// The only control in full colour, so that the DJ is easy to find. It has the two main colours
    /// of the cover or, if the user prefers, its picture.
    /// </summary>
    private void DrawDjButton(float centerX, float middle)
    {
        const float size = 36;
        bool isHovered = Widgets.AddHitArea(centerX - size / 2, middle - size / 2, size, size, () =>
            Window.ToggleOverlay(MainWindow.Overlay.Dj)
        );
        float grow = Widgets.GetHoverAmount(isHovered) - Widgets.GetPressAmount();
        var area = new RectangleF(centerX - size / 2, middle - size / 2, size, size);
        area.Inflate(grow, grow);
        DrawDjFace(area, Settings.ShowsCoverOnDj, _djClouds ??= CreateDjClouds());
        if (Window.OpenOverlay == MainWindow.Overlay.Dj)
        {
            using var border = new Pen(ToColor(InkColor), 2);
            Canvas.Graphics.DrawEllipse(border, area);
        }
        if (isHovered)
            Widgets.SetTooltip(Translate("Aura DJ"), centerX, middle);
    }

    private CloudPatch _djClouds;

    /// <summary>Each place that shows the button needs its own.</summary>
    internal CloudPatch CreateDjClouds() =>
        new(Window, new(16, 1.5f), (graphics, pixels) => Canvas.DrawOn(graphics, () =>
                {
                    float middle = pixels / Canvas.Scale / 2;
                    DrawSoundBars(middle, middle, 0xffffff);
                }), stopsInPause: true);

    internal void Release() => _djClouds?.Release();

    /// <summary>The settings also show it, to choose between both.</summary>
    internal void DrawDjFace(RectangleF area, bool showsCover, CloudPatch clouds)
    {
        string url = showsCover ? Player.CurrentTrack?.Cover : null;
        var cover = string.IsNullOrEmpty(url) ? null : Window.CoverStore.Find(url);
        if (cover != null)
        {
            Canvas.DrawPicture(cover, area.X, area.Y, area.Width, area.Height, area.Width / 2);
            DrawRecordDetails(area.X + area.Width / 2, area.Y + area.Height / 2, area.Width);
        }
        else
            clouds.Draw(area.X, area.Y, area.Width, area.Width / 2);
    }

    /// <summary>Four bars of sound, like those of a mixer.</summary>
    private void DrawSoundBars(float centerX, float centerY, int color)
    {
        const float width = 2.6f;
        const float step = 4.6f;
        float[] heights = [7, 15, 10.5f, 5];
        float left = centerX - (step * (heights.Length - 1) + width) / 2;
        for (int i = 0; i < heights.Length; i++)
            Canvas.FillRoundedRect(
                left + i * step,
                centerY - heights[i] / 2,
                width,
                heights[i],
                color,
                width / 2
            );
    }

    /// <summary>A groove and the hole, which turn a round picture into a record.</summary>
    private void DrawRecordDetails(float centerX, float centerY, float size)
    {
        float groove = size * .36f;
        using var pen = new Pen(Color.FromArgb(90, Color.Black), 1.2f);
        Canvas.Graphics.DrawEllipse(
            pen,
            centerX - groove,
            centerY - groove,
            2 * groove,
            2 * groove
        );
        float label = size * .19f;
        Canvas.FillRoundedRect(
            centerX - label,
            centerY - label,
            2 * label,
            2 * label,
            BackgroundColor,
            label
        );
        float hole = size * .06f;
        Canvas.FillRoundedRect(centerX - hole, centerY - hole, 2 * hole, 2 * hole, InkColor, hole);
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
            () => RunAndReport(Window.QueuePanel.ShuffleAsync),
            16,
            Player.SpotifyShuffle || Player.IsShuffling || Player.IsQueueShuffled
        );
        Widgets.DrawIconButton(
            Icons.Previous,
            centerX - 57,
            middle,
            () => RunAndReport(() => Player.SkipTrackAsync(-1)),
            19
        );
        bool isHovered = Widgets.AddHitArea(centerX - 24, middle - 24, 48, 48, () =>
            RunAndReport(Player.TogglePlaybackAsync)
        );
        if (isHovered)
            Widgets.SetTooltip(Window.DescribeIcon("play"), centerX, middle);
        Canvas.DrawPlayPauseIcon(
            centerX,
            middle,
            Player.IsPlaying,
            InkColor,
            1.25f + .12f * Widgets.GetHoverAmount(isHovered) - .15f * Widgets.GetPressAmount()
        );
        Widgets.DrawIconButton(
            Icons.Next,
            centerX + 57,
            middle,
            () => RunAndReport(() => Player.SkipTrackAsync(1)),
            19
        );
        Widgets.DrawIconButton(
            Player.RepeatMode == 2 ? Icons.RepeatOne : Icons.Repeat,
            centerX + 108,
            middle,
            () => RunAndReport(Player.CycleRepeatModeAsync),
            16,
            Player.RepeatMode != 0
        );
        DrawPlayerTools(middle, centerX + 134);
        int durationMs = Player.CurrentTrack?.Duration ?? 0;
        Widgets.DrawSlider(
            0,
            y + 1,
            Window.WindowWidth,
            durationMs > 0 ? (float)Player.ProgressMs / durationMs : 0,
            fraction => RunAndReport(() => Player.SeekAsync((int)(durationMs * fraction))),
            isAccent: true,
            describe: fraction =>
                Player.CurrentTrack?.Duration > 0
                    ? FormatClock((int)(Player.CurrentTrack.Duration * fraction))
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
            Player.CurrentTrack ?? (Player.IsWaitingForTrack ? Player.PreviousTrack : null)
        )?.Cover;
        DrawPlayerCover(cover ?? "", coverX, middle - coverSize / 2, coverSize);
        float shift = (1 - Motion.GetProgress(Window.TrackChangedAt, 245)) * 9;
        float x = textX + shift;
        float room = right - x - 46;
        if (Player.CurrentTrack == null)
        {
            Canvas.DrawLabel(
                Player.IsWaitingForTrack ? Translate("Switching…") : Translate("Nothing playing"),
                x,
                middle - 21,
                room,
                22,
                15,
                InkColor,
                1
            );
            if (Player.IsWaitingForTrack)
                Window.DrawLoadingIndicator(x, middle + 13, Math.Min(room, 128));
            else
                Canvas.DrawLabel(
                    Translate("Choose a song"),
                    x,
                    middle + 1,
                    room,
                    20,
                    13,
                    MutedColor
                );
            return;
        }
        float titleWidth = Math.Min(room, Canvas.MeasureText(Player.CurrentTrack.Title, 15, 1) + 4);
        float artistWidth = Math.Min(room, Canvas.MeasureText(Player.CurrentTrack.Artist, 13) + 4);
        float mixWidth = Player.IsMixing ? Window.MixLabel.Draw(x, middle + 11, 13) : 0;
        artistWidth = Math.Min(room, artistWidth + mixWidth);
        float textWidth = Math.Max(titleWidth, artistWidth);
        if (Widgets.AddHitArea(0, y + 13, textX + titleWidth, 34, () => Navigate(Page.NowPlaying)))
            Widgets.SetTooltip(Translate("Show lyrics"), x + titleWidth / 2, middle);
        Widgets.AddHitArea(0, y + 13, coverX + coverSize, 61, () => Navigate(Page.NowPlaying));
        Window.MenuTargets.Add((new(0, y + 13, x + titleWidth, 61), new(Player.CurrentTrack)));
        Window.DrawSongTitle(
            MainWindow.MarqueeSlot.Player,
            Player.CurrentTrack,
            x,
            middle - 21,
            room,
            22,
            15,
            InkColor
        );
        Window.DrawArtistLink(
            Player.CurrentTrack,
            x + mixWidth,
            middle + 1,
            room - mixWidth,
            20,
            13
        );
        Window.DrawHeart(Player.CurrentTrack, x + textWidth + 26, middle);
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
            Player.Volume / 100f,
            fraction => RunAndReport(() => Player.SetVolumeAsync((int)Math.Round(fraction * 100))),
            preview: fraction => Player.FollowVolume((int)Math.Round(fraction * 100))
        );
        VolumeArea = new(right - volumeWidth - 44, middle - 20, volumeWidth + 60, 40);
        float x = right - volumeWidth - 26;
        Widgets.DrawIconButton(
            Player.Volume == 0 ? Icons.Muted : Icons.Volume,
            x,
            middle,
            () =>
                RunAndReport(() =>
                    Player.SetVolumeAsync(Player.Volume > 0 ? 0 : Player.LastVolume)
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
        if (Player.CurrentTrack == null)
            return;
        string time =
            FormatClock(Player.ProgressMs) + " / " + FormatClock(Player.CurrentTrack.Duration);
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

    internal RectangleF VolumeArea { get; set; }
}
