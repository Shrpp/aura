namespace Aura;

internal sealed partial class MainWindow
{
    private const float TopBarHeight = 60;
    private const float PlayerHeight = 74;

    private bool _isMiniPlayer;
    private Rectangle _restoredBounds;

    private bool IsCollectionPage =>
        _page
            is Page.Playlists
                or Page.SavedAlbums
                or Page.FollowedArtists
                or Page.Liked
                or Page.Playlist
                or Page.Album
                or Page.Artist;

    private const int PlayerCoverMs = 380;

    private string _playerCover;
    private string _lastPlayerCover;
    private long _playerCoverAt;

    private void DrawTopBar()
    {
        if (CanGoBack)
            DrawIconButton(Icons.Back, 21, 30, NavigateBack, 15, false, 32);
        bool isLogoHovered = AddHitArea(_contentLeft, 10, 76, 40, () => Navigate(Page.Home));
        DrawWordmark(_graphics, _contentLeft + 8, 22, 16, ToColor(InkColor));
        if (isLogoHovered)
            SetTooltip(Translate("Home"), _contentLeft + 30, 30);
        float x = _contentLeft + 108;
        x = DrawTab(Translate("Home"), x, 14, _page == Page.Home, () => Navigate(Page.Home));
        x = DrawTab(Translate("Collection"), x, 14, IsCollectionPage, () =>
            Navigate(Page.Playlists)
        );
        float settingsX = DrawSettingsButton(_windowWidth - 138);
        float outputX = settingsX - 24 - DrawOutput(settingsX - 24, 30, 170);
        outputX -= DrawUpdateButton(outputX - 20);
        x = DrawSearchBar(x + 8, outputX - 30);
        DrawStickyTitle(x + 10, outputX - 30);
        DrawWindowButtons();
    }

    /// <returns>Where the button starts.</returns>
    private float DrawSettingsButton(float right)
    {
        const float iconSize = 21;
        float x = right - iconSize;
        int color = DrawTopBarButton(
            Translate("Settings"),
            x,
            iconSize,
            _page is Page.Settings or Page.LocalAudio or Page.StreamCounts or Page.Report,
            Page.Settings,
            out float hover
        );
        DrawGear(_graphics, x + iconSize / 2, 30.5f, iconSize, ToColor(color), hover);
        return x;
    }

    /// <summary>The area, name and line of a tab that shows an icon instead of text.</summary>
    /// <returns>The colour for the icon.</returns>
    private int DrawTopBarButton(
        string label,
        float x,
        float width,
        bool isSelected,
        Page page,
        out float hover
    )
    {
        bool isHovered = AddHitArea(x - 9, 12, width + 18, 38, () => Navigate(page));
        hover = GetHoverAmount(isHovered);
        if (isHovered)
            SetTooltip(label, x + width / 2, 30);
        if (isSelected)
            FillRoundedRect(x, 46, width, 2, InkColor, 1);
        return BlendRgb(isSelected ? InkColor : MutedColor, InkColor, hover);
    }

    /// <summary>The only control in full colour, so that the DJ is easy to find.</summary>
    private void DrawDjButton(float centerX, float middle)
    {
        const float size = 36;
        bool isHovered = AddHitArea(centerX - size / 2, middle - size / 2, size, size, () =>
            ToggleOverlay(Overlay.Dj)
        );
        float grow = GetHoverAmount(isHovered) - GetPressAmount();
        var area = new RectangleF(centerX - size / 2, middle - size / 2, size, size);
        area.Inflate(grow, grow);
        using (var brush = CreateHaloBrush(area))
            _graphics.FillEllipse(brush, area);
        if (_overlay == Overlay.Dj)
        {
            using var border = new Pen(ToColor(InkColor), 2);
            _graphics.DrawEllipse(border, area);
        }
        DrawRecord(_graphics, centerX, middle, 20, Color.Black);
        if (isHovered)
            SetTooltip(Translate("Aura DJ"), centerX, middle);
    }

    private void DrawWindowButtons()
    {
        DrawIconButton(
            Icons.Minimize,
            _windowWidth - 100,
            30,
            () => WindowState = FormWindowState.Minimized,
            10
        );
        DrawIconButton(
            WindowState == FormWindowState.Maximized ? Icons.Restore : Icons.Maximize,
            _windowWidth - 62,
            30,
            ToggleMaximize,
            10
        );
        DrawIconButton(Icons.Close, _windowWidth - 24, 30, Close, 10);
    }

    /// <summary>Repeats the page name once its large title has scrolled out of view.</summary>
    private void DrawStickyTitle(float left, float right)
    {
        float titleLeavesAt = _page == Page.Artist ? ArtistPhotoHeight - 150 : 230;
        if (
            _page is not (Page.Playlist or Page.Liked or Page.Album or Page.Artist)
            || _isFilteringList
            || _scrollPosition * ScrollStep < titleLeavesAt
        )
            return;
        string title = GetPageCaption();
        float width = Math.Min(right - left, MeasureText(title, 15, 1) + 2);
        DrawLabel(title, right - width, 14, width, 32, 15, InkColor, 1);
    }

    private string GetPageCaption() =>
        _page switch
        {
            Page.StreamCounts => Translate("Play counts"),
            Page.Report => Translate("Report a problem"),
            Page.Artist => _currentItem?.Name ?? Translate("Artist"),
            Page.Search => Translate("Search"),
            Page.Liked => Translate("Liked Songs"),
            Page.Playlists => Translate("Collection"),
            Page.Queue => Translate("Queue"),
            Page.Playlist => _currentItem?.Name ?? "Playlist",
            Page.Album => _currentItem?.Name ?? Translate("Album"),
            Page.NowPlaying => Translate("Now playing"),
            Page.Settings => Translate("Settings"),
            Page.Devices => Translate("Devices"),
            Page.LocalAudio => Translate("Audio on this PC"),
            _ => Translate("Home"),
        };

    private void DrawPlayerBar()
    {
        float y = _playerTop;
        float centerX = _windowWidth / 2;
        float middle = y + PlayerHeight / 2 + 1;
        FillRoundedRect(0, y, _windowWidth, PlayerHeight + 1, BackgroundColor);
        AnimateTrackChange();
        DrawPlayerTrack(y, centerX - 150);
        DrawIconButton(
            Icons.Shuffle,
            centerX - 108,
            middle,
            () => RunAndReport(ShuffleQueueAsync),
            16,
            _spotifyShuffle || _isShuffling || IsQueueShuffled
        );
        DrawIconButton(
            Icons.Previous,
            centerX - 57,
            middle,
            () => RunAndReport(() => SkipTrackAsync(-1)),
            19
        );
        bool isHovered = AddHitArea(centerX - 24, middle - 24, 48, 48, () =>
            RunAndReport(TogglePlaybackAsync)
        );
        if (isHovered)
            SetTooltipForIcon("play", centerX, middle);
        DrawPlayPauseIcon(
            centerX,
            middle,
            _isPlaying,
            InkColor,
            1.25f + .12f * GetHoverAmount(isHovered) - .15f * GetPressAmount()
        );
        DrawIconButton(
            Icons.Next,
            centerX + 57,
            middle,
            () => RunAndReport(() => SkipTrackAsync(1)),
            19
        );
        DrawIconButton(
            _repeatMode == 2 ? Icons.RepeatOne : Icons.Repeat,
            centerX + 108,
            middle,
            () => RunAndReport(CycleRepeatModeAsync),
            16,
            _repeatMode != 0
        );
        DrawPlayerTools(middle, centerX + 134);
        int durationMs = _currentTrack?.Duration ?? 0;
        DrawSlider(
            0,
            y + 1,
            _windowWidth,
            durationMs > 0 ? (float)ProgressMs / durationMs : 0,
            fraction => RunAndReport(() => SeekAsync((int)(durationMs * fraction))),
            true
        );
    }

    /// <summary>The cover of the next song comes up and pushes the last one out.</summary>
    private void DrawPlayerCover(string cover, float x, float y, float size)
    {
        if (cover != _playerCover)
        {
            _lastPlayerCover = _playerCover;
            _playerCover = cover;
            _playerCoverAt = NowMs;
            Animate(PlayerCoverMs);
        }
        float progress = GetAnimationProgress(_playerCoverAt, PlayerCoverMs);
        if (progress >= 1 || _lastPlayerCover == null)
        {
            DrawCover(cover, x, y, size);
            return;
        }
        var state = _graphics.Save();
        _graphics.SetClip(new RectangleF(x, y, size, size), CombineMode.Intersect);
        DrawCover(_lastPlayerCover, x, y - size * progress, size);
        DrawCover(cover, x, y + size * (1 - progress), size);
        _graphics.Restore(state);
    }

    private void DrawPlayerTrack(float y, float right)
    {
        float middle = y + PlayerHeight / 2 + 1;
        const float coverSize = 52;
        const float coverX = 14;
        const float textX = coverX + coverSize + 14;
        string cover = (_currentTrack ?? (IsWaitingForTrack ? _previousTrack : null))?.Cover;
        DrawPlayerCover(cover ?? "", coverX, middle - coverSize / 2, coverSize);
        float shift = (1 - GetAnimationProgress(_trackChangedAt, 245)) * 9;
        float x = textX + shift;
        float room = right - x - 46;
        if (_currentTrack == null)
        {
            DrawLabel(
                IsWaitingForTrack ? Translate("Switching…") : Translate("Nothing playing"),
                x,
                middle - 21,
                room,
                22,
                15,
                InkColor,
                1
            );
            DrawLabel(
                IsWaitingForTrack ? "Spotify" : Translate("Choose a song"),
                x,
                middle + 1,
                room,
                20,
                13,
                MutedColor
            );
            return;
        }
        float titleWidth = Math.Min(room, MeasureText(_currentTrack.Title, 15, 1) + 4);
        float artistWidth = Math.Min(room, MeasureText(_currentTrack.Artist, 13) + 4);
        float textWidth = Math.Max(titleWidth, artistWidth);
        if (AddHitArea(0, y + 13, textX + titleWidth, 34, () => Navigate(Page.NowPlaying)))
            SetTooltip(Translate("Show lyrics"), x + titleWidth / 2, middle);
        AddHitArea(0, y + 13, coverX + coverSize, 61, () => Navigate(Page.NowPlaying));
        _menuTargets.Add((new(0, y + 13, x + titleWidth, 61), new(_currentTrack)));
        DrawSongTitle(MarqueeSlot.Player, _currentTrack, x, middle - 21, room, 22, 15, InkColor);
        DrawArtistLink(_currentTrack, x, middle + 1, room, 20, 13);
        DrawHeart(_currentTrack, x + textWidth + 26, middle);
    }

    /// <summary>Time, DJ, lyrics, queue, mini player and volume, from right to left.</summary>
    private void DrawPlayerTools(float middle, float left)
    {
        float right = _windowWidth - 26;
        float volumeWidth = _windowWidth < 1010 ? 58 : 84;
        DrawSlider(
            right - volumeWidth,
            middle,
            volumeWidth,
            _volume / 100f,
            fraction => RunAndReport(() => SetVolumeAsync((int)Math.Round(fraction * 100))),
            preview: fraction => FollowVolume((int)Math.Round(fraction * 100))
        );
        _volumeArea = new(right - volumeWidth - 44, middle - 20, volumeWidth + 60, 40);
        float x = right - volumeWidth - 26;
        DrawIconButton(
            _volume == 0 ? Icons.Muted : Icons.Volume,
            x,
            middle,
            () => RunAndReport(() => SetVolumeAsync(_volume > 0 ? 0 : _lastVolume)),
            17
        );
        DrawIconButton(Icons.MiniPlayer, x - 38, middle, ToggleMiniPlayer, 16);
        DrawIconButton(
            Icons.Queue,
            x - 76,
            middle,
            () => ToggleOverlay(Overlay.Queue),
            18,
            _overlay == Overlay.Queue
        );
        DrawIconButton(
            Icons.Microphone,
            x - 114,
            middle,
            ToggleNowPlaying,
            17,
            _page == Page.NowPlaying
        );
        DrawDjButton(x - 158, middle);
        float timeRight = x - 196;
        if (_currentTrack == null)
            return;
        string time = FormatClock(ProgressMs) + " / " + FormatClock(_currentTrack.Duration);
        float timeWidth = MeasureText(time, 13) + 4;
        if (timeRight - timeWidth >= left)
            DrawLabel(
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

    private void DrawMiniPlayer()
    {
        FillRoundedRect(0, 0, _windowWidth, _windowHeight, BackgroundColor);
        // The whole mini player changes the volume with the wheel.
        _volumeArea = new(0, 0, _windowWidth, _windowHeight);
        DrawCover(_currentTrack?.Cover, 10, 10, _windowHeight - 20);
        const float buttonsWidth = 212;
        float x = _windowHeight + 4;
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
        if (_currentTrack?.Duration > 0)
            FillRoundedRect(
                0,
                _windowHeight - 2,
                _windowWidth * ProgressMs / _currentTrack.Duration,
                2,
                AccentColor
            );
    }

    private void ToggleMaximize()
    {
        if (!_isMiniPlayer)
            WindowState =
                WindowState == FormWindowState.Maximized
                    ? FormWindowState.Normal
                    : FormWindowState.Maximized;
    }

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
            MinimumSize = new Size(ToPixels(438), ToPixels(76));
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
        LayoutInputs();
        Invalidate();
    }
}
