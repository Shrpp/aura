namespace Aura;

/// <summary>
/// The small window that stays on top. While a song with timed lyrics plays, it shows the line
/// that is sung. The controls take its place when the pointer comes in.
/// </summary>
internal sealed partial class MainWindow
{
    private const float MiniWidth = 438;
    private const float MiniHeight = 76;

    private void ToggleMiniPlayer()
    {
        if (_overlay != Overlay.None)
            CloseOverlay();
        if (_isFullScreen)
            LeaveFullScreen();
        if (!_isMiniPlayer)
        {
            if (WindowState == FormWindowState.Maximized)
                WindowState = FormWindowState.Normal;
            _restoredBounds = Bounds;
            _isMiniPlayer = true;
            MinimumSize = new Size(ToPixels(MiniWidth), ToPixels(MiniHeight));
            Size = MinimumSize;
            var area = Screen.FromControl(this).WorkingArea;
            Location = new Point(area.Right - Width - 24, area.Bottom - Height - 24);
            TopMost = true;
        }
        else
        {
            _isMiniPlayer = false;
            TopMost = false;
            MinimumSize = new Size(ToPixels(880), ToPixels(610));
            Bounds = _restoredBounds;
        }
        _focusedHitArea = -1;
        // The window moved away from the pointer, and Windows may not say so.
        _pointer = new(-1, -1);
        UpdateLyricsPage();
        LayoutInputs();
        Invalidate();
    }

    /// <summary>The line for the mini player, or -1 when its controls must show.</summary>
    private int FindMiniLyric()
    {
        bool isInUse = _pointer.X >= 0 || _focusedHitArea >= 0;
        return _settings.ShowsMiniLyrics && _isPlaying && _currentTrack != null && !isInUse
            ? _lyrics.FindLineAt(LyricLinePositionMs)
            : -1;
    }

    private void DrawMiniPlayer()
    {
        FillRoundedRect(0, 0, _windowWidth, _windowHeight, BackgroundColor);
        // The whole mini player changes the volume with the wheel.
        _volumeArea = new(0, 0, _windowWidth, _windowHeight);
        DrawCover(_currentTrack?.Cover, 10, 10, _windowHeight - 20);
        // The controls always exist, so that the keyboard can reach them under the lyrics.
        DrawMiniControls();
        float x = _windowHeight + 4;
        int line = FindMiniLyric();
        if (line >= 0)
            DrawMiniLyric(line, x);
        else
            DrawMiniTrack(x);
        // Before the first line there is nothing to show yet, but it still has to arrive on time.
        if (_settings.ShowsMiniLyrics && _lyrics.Times.Length > 0)
            ScheduleNextLyric(_lyrics.FindLineAt(LyricLinePositionMs));
        if (_currentTrack?.Duration > 0)
            FillRoundedRect(
                0,
                _windowHeight - 2,
                _windowWidth * ProgressMs / _currentTrack.Duration,
                2,
                AccentColor
            );
    }

    private void DrawMiniTrack(float x)
    {
        const float buttonsWidth = 212;
        float room = _windowWidth - x - buttonsWidth;
        if (_currentTrack == null)
            DrawLabel(
                IsWaitingForTrack ? Translate("Switching…") : "Aura",
                x,
                15,
                room,
                24,
                15,
                InkColor,
                1
            );
        else
            DrawSongTitle(MarqueeSlot.Mini, _currentTrack, x, 15, room, 24, 15, InkColor);
        DrawLabel(
            _currentTrack?.Artist ?? (IsWaitingForTrack ? "Spotify" : Translate("Not connected")),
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
        float room = _windowWidth - x - 16;
        if (line != _lastLyricLine)
        {
            _lyricLineChangedAt = NowMs;
            _lastLyricLine = line;
            Animate(LyricFadeMs);
        }
        FillRoundedRect(x - 4, 0, _windowWidth - x + 4, _windowHeight, BackgroundColor);
        string song = _currentTrack.Title + "  ·  " + _currentTrack.Artist;
        DrawLabel(song, x, 8, room, 18, 12, MutedColor);

        string text = _lyrics.Lines[line];
        // A short line is large. A long one gets smaller until its two rows fit.
        float size = 18;
        float height = MeasureParagraph(text, room, size);
        while (height > textHeight && size > 11)
            height = MeasureParagraph(text, room, --size);
        float change = GetAnimationProgress(_lyricLineChangedAt, LyricFadeMs);
        DrawParagraph(
            text,
            x,
            textTop + (textHeight - height) / 2 + 5 * (1 - change),
            room,
            size,
            BlendRgb(BackgroundColor, InkColor, change),
            1
        );
    }

    private float MeasureParagraph(string text, float width, float size) =>
        _graphics.MeasureString(text, GetFont(size, 1), (int)width, TypographicFormat).Height;

    private void DrawMiniControls()
    {
        DrawIconButton(Icons.Previous, _windowWidth - 184, 37, () =>
            RunAndReport(() => SkipTrackAsync(-1))
        );
        bool isHovered = AddHitArea(_windowWidth - 162, 17, 40, 40, () =>
            RunAndReport(TogglePlaybackAsync)
        );
        DrawPlayPauseIcon(
            _windowWidth - 142,
            37,
            _isPlaying,
            InkColor,
            1.05f + .1f * GetHoverAmount(isHovered)
        );
        DrawIconButton(Icons.Next, _windowWidth - 100, 37, () =>
            RunAndReport(() => SkipTrackAsync(1))
        );
        DrawIconButton(Icons.MiniPlayer, _windowWidth - 56, 37, ToggleMiniPlayer, 14);
        DrawIconButton(Icons.Close, _windowWidth - 21, 37, Close, 10, false, 28);
    }
}
