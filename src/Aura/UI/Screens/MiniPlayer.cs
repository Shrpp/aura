namespace Aura;

/// <summary>
/// The small window that stays on top. While a song with timed lyrics plays, it shows the line
/// that is sung. The controls take its place when the pointer comes in.
/// </summary>
internal sealed partial class MiniPlayer(MainWindow window) : AppScreen(window)
{
    internal const float MiniWidth = 438;
    internal const float MiniHeight = 76;

    internal void Toggle()
    {
        if (Window.OpenOverlay != MainWindow.Overlay.None)
            Window.CloseOverlay();
        if (Window.IsFullScreen)
            Window.LeaveFullScreen();
        if (!Window.IsMiniPlayer)
        {
            if (Window.WindowState == FormWindowState.Maximized)
                Window.WindowState = FormWindowState.Normal;
            Window.RestoredBounds = Window.Bounds;
            Window.IsMiniPlayer = true;
            Window.MinimumSize = new Size(Canvas.ToPixels(MiniWidth), Canvas.ToPixels(MiniHeight));
            Window.Size = Window.MinimumSize;
            var area = Screen.FromControl(Window).WorkingArea;
            Window.Location = new Point(
                area.Right - Window.Width - 24,
                area.Bottom - Window.Height - 24
            );
            Window.TopMost = true;
        }
        else
        {
            Window.IsMiniPlayer = false;
            Window.TopMost = false;
            Window.MinimumSize = new Size(Canvas.ToPixels(880), Canvas.ToPixels(610));
            Window.Bounds = Window.RestoredBounds;
        }
        Widgets.FocusedArea = -1;
        // The window moved away from the pointer, and Windows may not say so.
        Widgets.Pointer = new(-1, -1);
        Window.NowPlayingScreen.UpdateLyricsPage();
        Window.LayoutInputs();
        Invalidate();
    }

    /// <summary>The line for the mini player, or -1 when its controls must show.</summary>
    internal int FindMiniLyric()
    {
        bool isInUse = Widgets.Pointer.X >= 0 || Widgets.FocusedArea >= 0;
        return
            Settings.ShowsMiniLyrics && Player.IsPlaying && Player.CurrentTrack != null && !isInUse
            ? Window.NowPlayingScreen.SongLyrics.Current.FindLineAt(
                Window.NowPlayingScreen.LyricLinePositionMs
            )
            : -1;
    }

    internal void Draw()
    {
        Canvas.FillRoundedRect(0, 0, Window.WindowWidth, Window.WindowHeight, BackgroundColor);
        // The whole mini player changes the volume with the wheel.
        Window.PlayerBar.VolumeArea = new(0, 0, Window.WindowWidth, Window.WindowHeight);
        DrawCover(Player.CurrentTrack?.Cover, 10, 10, Window.WindowHeight - 20);
        // The controls always exist, so that the keyboard can reach them under the lyrics.
        DrawMiniControls();
        float x = Window.WindowHeight + 4;
        int line = FindMiniLyric();
        if (line >= 0)
            DrawMiniLyric(line, x);
        else
            DrawMiniTrack(x);
        // Before the first line there is nothing to show yet, but it still has to arrive on time.
        if (Settings.ShowsMiniLyrics && Window.NowPlayingScreen.SongLyrics.Current.Times.Length > 0)
            Window.NowPlayingScreen.ScheduleNextLyric(
                Window.NowPlayingScreen.SongLyrics.Current.FindLineAt(
                    Window.NowPlayingScreen.LyricLinePositionMs
                )
            );
        if (Player.CurrentTrack?.Duration > 0)
            Canvas.FillRoundedRect(
                0,
                Window.WindowHeight - 2,
                Window.WindowWidth * Player.ProgressMs / Player.CurrentTrack.Duration,
                2,
                Window.Backdrop.AccentColor
            );
    }

    private void DrawMiniTrack(float x)
    {
        const float buttonsWidth = 212;
        float room = Window.WindowWidth - x - buttonsWidth;
        if (Player.CurrentTrack == null)
            Canvas.DrawLabel(
                Player.IsWaitingForTrack ? Translate("Switching…") : "Aura",
                x,
                15,
                room,
                24,
                15,
                InkColor,
                1
            );
        else
            Window.DrawSongTitle(
                MainWindow.MarqueeSlot.Mini,
                Player.CurrentTrack,
                x,
                15,
                room,
                24,
                15,
                InkColor
            );
        if (Player.IsWaitingForTrack)
        {
            Window.DrawLoadingIndicator(x, 50, Math.Min(room, 128));
            return;
        }
        Canvas.DrawLabel(
            Player.CurrentTrack?.Artist ?? Translate("Not connected"),
            x,
            38,
            room,
            21,
            13,
            MutedColor
        );
    }

    private void DrawMiniLyric(int line, float x)
    {
        const float textTop = 27;
        const float textHeight = 42;
        float room = Window.WindowWidth - x - 16;
        if (line != Window.NowPlayingScreen.LastLyricLine)
        {
            Window.NowPlayingScreen.LyricLineChangedAt = NowMs;
            Window.NowPlayingScreen.LastLyricLine = line;
            Motion.Animate(NowPlayingScreen.LyricFadeMs);
        }
        Canvas.FillRoundedRect(
            x - 4,
            0,
            Window.WindowWidth - x + 4,
            Window.WindowHeight,
            BackgroundColor
        );
        string song = Player.CurrentTrack.Title + "  ·  " + Player.CurrentTrack.Artist;
        Canvas.DrawLabel(song, x, 8, room, 18, 12, MutedColor);

        string text = Window.NowPlayingScreen.SongLyrics.Current.Lines[line];
        // A short line is large. A long one gets smaller until its two rows fit.
        float size = 18;
        float height = Canvas.MeasureParagraph(text, room, size, 1);
        while (height > textHeight && size > 11)
            height = Canvas.MeasureParagraph(text, room, --size, 1);
        float change = Motion.GetProgress(
            Window.NowPlayingScreen.LyricLineChangedAt,
            NowPlayingScreen.LyricFadeMs
        );
        Canvas.DrawParagraph(
            text,
            x,
            textTop + (textHeight - height) / 2 + 5 * (1 - change),
            room,
            size,
            BlendRgb(BackgroundColor, InkColor, change),
            1
        );
    }

    private void DrawMiniControls()
    {
        Widgets.DrawIconButton(Icons.Previous, Window.WindowWidth - 184, 37, () =>
            RunAndReport(() => Player.SkipTrackAsync(-1))
        );
        bool isHovered = Widgets.AddHitArea(Window.WindowWidth - 162, 17, 40, 40, () =>
            RunAndReport(Player.TogglePlaybackAsync)
        );
        Canvas.DrawPlayPauseIcon(
            Window.WindowWidth - 142,
            37,
            Player.IsPlaying,
            InkColor,
            1.05f + .1f * Widgets.GetHoverAmount(isHovered)
        );
        Widgets.DrawIconButton(Icons.Next, Window.WindowWidth - 100, 37, () =>
            RunAndReport(() => Player.SkipTrackAsync(1))
        );
        Widgets.DrawIconButton(Icons.MiniPlayer, Window.WindowWidth - 56, 37, Toggle, 14);
        Widgets.DrawIconButton(
            Icons.Close,
            Window.WindowWidth - 21,
            37,
            Window.Close,
            10,
            false,
            28
        );
    }
}
