namespace Aura;

/// <summary>Opens the window where it was, unless that screen is no longer there.</summary>
internal sealed partial class MainWindow
{
    private void RestoreWindowPlace()
    {
        int[] saved = _settings.WindowBounds;
        if (_isTestMode || saved?.Length != 4)
            return;
        var bounds = new Rectangle(saved[0], saved[1], saved[2], saved[3]);
        if (!IsReachable(bounds, Screen.AllScreens.Select(screen => screen.WorkingArea)))
            return;
        StartPosition = FormStartPosition.Manual;
        Bounds = bounds;
        if (_settings.IsMaximized)
            WindowState = FormWindowState.Maximized;
    }

    /// <summary>The top bar must be on a screen, because the window is moved from there.</summary>
    internal static bool IsReachable(Rectangle bounds, IEnumerable<Rectangle> screens)
    {
        const int minVisible = 200;
        var topBar = new Rectangle(bounds.X, bounds.Y, bounds.Width, (int)TopBarHeight);
        return screens.Any(screen =>
        {
            var visible = Rectangle.Intersect(screen, topBar);
            return visible.Width >= minVisible && visible.Height >= topBar.Height / 2;
        });
    }

    private void SaveWindowPlace()
    {
        if (_isTestMode)
            return;
        var bounds =
            _isMiniPlayer || _isFullScreen ? _restoredBounds
            : WindowState == FormWindowState.Normal ? Bounds
            : RestoreBounds;
        _settings.WindowBounds = [bounds.X, bounds.Y, bounds.Width, bounds.Height];
        _settings.IsMaximized = _isFullScreen
            ? _wasMaximized
            : WindowState == FormWindowState.Maximized;
        try
        {
            _settings.Save(AppSettings.DefaultFile);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The window simply opens in the middle next time.
        }
    }
}
