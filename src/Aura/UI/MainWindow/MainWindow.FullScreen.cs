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

    internal bool IsFullScreen { get; set; }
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

    internal void ToggleFullScreen()
    {
        if (OpenOverlay == Overlay.Welcome)
            return;
        if (IsFullScreen)
        {
            LeaveFullScreen();
            if (_returnsFromFullScreen)
                NavigateBack();
            return;
        }
        if (IsMiniPlayer)
            MiniPlayer.Toggle();
        if (OpenOverlay != Overlay.None)
            CloseOverlay();
        _returnsFromFullScreen = Page != Page.NowPlaying;
        if (_returnsFromFullScreen)
            Navigate(Page.NowPlaying);
        // Windows may move the window to another screen once it is no longer maximized.
        var screen = Screen.FromControl(this).Bounds;
        _wasMaximized = WindowState == FormWindowState.Maximized;
        WindowState = FormWindowState.Normal;
        RestoredBounds = Bounds;
        IsFullScreen = true;
        RoundWindow(Handle, false);
        Bounds = screen;
        _lastPointerPlace = Cursor.Position;
        ShowControls();
        FinishScreenChange();
    }

    internal void LeaveFullScreen()
    {
        IsFullScreen = false;
        ShowPointer();
        RoundWindow(Handle);
        Bounds = RestoredBounds;
        if (_wasMaximized)
            WindowState = FormWindowState.Maximized;
        FinishScreenChange();
    }

    private void FinishScreenChange()
    {
        Widgets.FocusedArea = -1;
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
        Motion.Animate(ControlsSlideMs);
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
        if (hasMoved && IsFullScreen)
            ShowControls();
        return !hasMoved && (IsFullScreen || OpenOverlay == Overlay.Palette);
    }

    private void CheckFullScreen(long now)
    {
        if (!IsFullScreen || WindowState == FormWindowState.Minimized)
            return;
        if (Player.IsPlaying)
            _ = SetThreadExecutionState(DisplayRequired);
        bool isInUse =
            OpenOverlay != Overlay.None
            || Player.CurrentTrack == null
            || Widgets.IsDragging
            || Widgets.FocusedArea >= 0
            || OpenMenu is { IsDisposed: false, Visible: true };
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
        Widgets.Pointer = new(-1, -1);
        UpdateHover(-1);
        if (Bounds.Contains(Cursor.Position) && !IsTestMode && !_isPointerHidden)
        {
            Cursor.Hide();
            _isPointerHidden = true;
        }
        Motion.Animate(ControlsSlideMs);
        Invalidate();
    }

    /// <summary>The player and the way out, which slide in from the edges.</summary>
    private void DrawFullScreenControls()
    {
        float progress = Motion.GetProgress(_controlsChangedAt, ControlsSlideMs);
        float shown = _showsControls ? progress : 1 - progress;
        if (shown <= 0)
        {
            // The wheel must not change the volume where the player was.
            PlayerBar.VolumeArea = default;
            AnimateTrackChange();
            return;
        }
        float playerTop = PlayerTop;
        PlayerTop = WindowHeight - PlayerHeight * shown;
        PlayerBar.Draw();
        PlayerTop = playerTop;
        if (OpenOverlay == Overlay.None)
            Widgets.DrawIconButton(
                Icons.ExitFullScreen,
                WindowWidth - 34,
                34 - TopBarHeight * (1 - shown),
                ToggleFullScreen,
                18
            );
    }
}
