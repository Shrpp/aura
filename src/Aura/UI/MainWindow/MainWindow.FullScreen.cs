namespace Aura;

/// <summary>
/// The cover and the lyrics alone on a whole screen, for a television or a second monitor. The
/// controls come up when the pointer moves and leave again after a moment.
/// </summary>
internal sealed partial class MainWindow
{
    private const int ControlsShownMs = 2600;
    private const int ControlsSlideMs = 220;

    // Tells Windows that someone is looking at the screen.
    private const uint DisplayRequired = 2;

    private bool _isFullScreen;
    private bool _wasMaximized;

    /// <summary>Full screen opened the lyrics, so leaving it returns to the earlier page.</summary>
    private bool _returnsFromFullScreen;
    private bool _showsControls;
    private long _controlsChangedAt;
    private long _controlsUntil;
    private bool _isPointerHidden;
    private Point _lastPointerPlace;

    [DllImport("kernel32.dll")]
    private static extern uint SetThreadExecutionState(uint state);

    private void ToggleFullScreen()
    {
        if (_overlay == Overlay.Welcome)
            return;
        if (_isFullScreen)
        {
            LeaveFullScreen();
            if (_returnsFromFullScreen)
                NavigateBack();
            return;
        }
        if (_isMiniPlayer)
            ToggleMiniPlayer();
        if (_overlay != Overlay.None)
            CloseOverlay();
        _returnsFromFullScreen = _page != Page.NowPlaying;
        if (_returnsFromFullScreen)
            Navigate(Page.NowPlaying);
        // Windows may move the window to another screen once it is no longer maximized.
        var screen = Screen.FromControl(this).Bounds;
        _wasMaximized = WindowState == FormWindowState.Maximized;
        WindowState = FormWindowState.Normal;
        _restoredBounds = Bounds;
        _isFullScreen = true;
        RoundWindow(Handle, false);
        Bounds = screen;
        _lastPointerPlace = Cursor.Position;
        ShowControls();
        FinishScreenChange();
    }

    private void LeaveFullScreen()
    {
        _isFullScreen = false;
        ShowPointer();
        RoundWindow(Handle);
        Bounds = _restoredBounds;
        if (_wasMaximized)
            WindowState = FormWindowState.Maximized;
        FinishScreenChange();
    }

    private void FinishScreenChange()
    {
        _widgets.FocusedArea = -1;
        LayoutInputs();
        Invalidate();
    }

    private void ShowControls()
    {
        _controlsUntil = NowMs + ControlsShownMs;
        ShowPointer();
        if (_showsControls)
            return;
        _showsControls = true;
        _controlsChangedAt = NowMs;
        _motion.Animate(ControlsSlideMs);
    }

    private void ShowPointer()
    {
        if (_isPointerHidden)
            Cursor.Show();
        _isPointerHidden = false;
    }

    /// <summary>
    /// Windows also reports a pointer that did not move, for example after a resize. It must not
    /// bring the controls back, nor choose a row of the palette while the user types.
    /// </summary>
    private bool IgnoresPointer()
    {
        bool hasMoved = Cursor.Position != _lastPointerPlace;
        _lastPointerPlace = Cursor.Position;
        if (hasMoved && _isFullScreen)
            ShowControls();
        return !hasMoved && (_isFullScreen || _overlay == Overlay.Palette);
    }

    private void CheckFullScreen(long now)
    {
        if (!_isFullScreen || WindowState == FormWindowState.Minimized)
            return;
        if (_isPlaying)
            _ = SetThreadExecutionState(DisplayRequired);
        bool isInUse =
            _overlay != Overlay.None
            || _currentTrack == null
            || _widgets.IsDragging
            || _widgets.FocusedArea >= 0
            || _menu is { IsDisposed: false, Visible: true };
        if (isInUse)
            ShowControls();
        else if (_showsControls && now >= _controlsUntil)
            HideControls();
    }

    private void HideControls()
    {
        _showsControls = false;
        _controlsChangedAt = NowMs;
        // The line under a hidden pointer must not stay lit.
        _widgets.Pointer = new(-1, -1);
        UpdateHover(-1);
        if (Bounds.Contains(Cursor.Position) && !_isTestMode && !_isPointerHidden)
        {
            Cursor.Hide();
            _isPointerHidden = true;
        }
        _motion.Animate(ControlsSlideMs);
        Invalidate();
    }

    /// <summary>The player and the way out, which slide in from the edges.</summary>
    private void DrawFullScreenControls()
    {
        float progress = _motion.GetProgress(_controlsChangedAt, ControlsSlideMs);
        float shown = _showsControls ? progress : 1 - progress;
        if (shown <= 0)
        {
            // The wheel must not change the volume where the player was.
            _volumeArea = default;
            AnimateTrackChange();
            return;
        }
        float playerTop = _playerTop;
        _playerTop = _windowHeight - PlayerHeight * shown;
        DrawPlayerBar();
        _playerTop = playerTop;
        if (_overlay == Overlay.None)
            _widgets.DrawIconButton(
                Icons.ExitFullScreen,
                _windowWidth - 34,
                34 - TopBarHeight * (1 - shown),
                ToggleFullScreen,
                18
            );
    }
}
